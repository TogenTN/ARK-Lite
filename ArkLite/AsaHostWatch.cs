using System.Buffers.Binary;
using System.Windows.Controls;
using System.Windows.Threading;
namespace ArkLite;

internal enum HostPhase { Idle, Starting, Ready, Running, StoppedEarly, Unknown }
internal sealed record HostStatus(AsaServer? Host,LocalServer? Process,HostPhase Phase)
{
    // The binding and a recent statement from this server are both required.
    // Seeing an EXE or a line left by yesterday's world is not sufficient.
    [DllImport("iphlpapi.dll")]
    static extern uint GetExtendedUdpTable(IntPtr table,ref int length,bool sort,int family,int type,uint reserved);
    internal static bool HasPort(int pid,int port)
    {
        int bytes=0;
        GetExtendedUdpTable(IntPtr.Zero,ref bytes,false,2,1,0);
        if(bytes<4||bytes>16*1024*1024)return false;
        IntPtr buf=Marshal.AllocHGlobal(bytes);
        try{
            if(GetExtendedUdpTable(buf,ref bytes,false,2,1,0)!=0)return false;
            int count=Marshal.ReadInt32(buf);
            if(count<0||count>(bytes-4)/12)return false;
            for(int i=0;i<count;i++){
                int start=4+i*12;
                if(Marshal.ReadInt32(buf,start+8)!=pid)continue;
                if(BinaryPrimitives.ReverseEndianness((ushort)Marshal.ReadInt32(buf,start+4))==port)return true;
            }
            return false;
        }finally{Marshal.FreeHGlobal(buf);}
    }
    internal static bool ReadyLine(string line,DateTime start,DateTime now)
    {
        int at=line.IndexOf('[');
        if(at>0&&!line.AsSpan(0,at).TrimStart('\uFEFF').Trim().IsEmpty)return false;
        if(at<0||line.Length-at<25||line[24+at]!=']'||
           !DateTime.TryParseExact(line.AsSpan(at+1,23),"yyyy.MM.dd-HH.mm.ss:fff",CultureInfo.InvariantCulture,
           DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out DateTime stamp))return false;
        if(stamp<start.AddSeconds(-1)||stamp>now.AddSeconds(2))return false;
        // Ignore player text that quotes the engine message.
        var body=line.AsSpan(at+25).TrimStart();
        if(!body.IsEmpty&&body[0]=='['){
            int last=body.IndexOf(']');
            if(last<1||!long.TryParse(body[1..last].Trim(),out _))return false;
            body=body[(last+1)..].TrimStart();
        }
        return body.StartsWith("Server has completed startup and is now advertising for join.",StringComparison.Ordinal);
    }
    // The on-screen log shows only 65 redacted lines. On reopening a busy server
    // its startup event can be far older. Inspect bounded regions and return only
    // a yes/no answer, without retaining or displaying the raw log.
    internal static bool StartupSeen(Stream log,DateTime start,DateTime now)
    {
        const int first=512*1024,last=64*1024;
        long length=log.Length;
        if(length==0)return false;
        var buffer=System.Buffers.ArrayPool<byte>.Shared.Rent((int)Math.Min(first,length));
        try{
            bool Scan(long from,int size)
            {
                log.Position=from;
                int count=log.ReadAtLeast(buffer.AsSpan(0,size),size,throwOnEndOfStream:false);
                var data=buffer.AsSpan(0,count);
                if(from>0){
                    int skip=data.IndexOf((byte)'\n');
                    if(skip<0)return false;
                    data=data[(skip+1)..];
                }
                while(!data.IsEmpty){
                    int stop=data.IndexOf((byte)'\n');
                    var row=stop<0?data:data[..stop];
                    if(row.Length<=1024&&row.IndexOf("Server has completed startup and is now advertising for join."u8)>=0
                       &&ReadyLine(Encoding.UTF8.GetString(row),start,now))return true;
                    if(stop<0)break;
                    data=data[(stop+1)..];
                }
                return false;
            }
            return Scan(0,(int)Math.Min(first,length))||
                (length>first&&Scan(length-last-1024,last+1024));
        }finally{System.Buffers.ArrayPool<byte>.Shared.Return(buffer,clearArray:true);}
    }
    static bool StartupSeen(string root,DateTime start,DateTime now)
    {
        var path=Path.Combine(GameSettings.Saved(root),"Logs","ShooterGame.log");
        PathRules.CheckNoLinks(path);
        if(!File.Exists(path))return false;
        using var log=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        return StartupSeen(log,start,now);
    }
    internal static HostPhase PhaseFor(LocalServer? found,LocalServer? started,LocalServer? lastReady,
        bool bound,bool message,DateTime now)
    {
        if(found==null)return started!=null&&started!=lastReady?HostPhase.StoppedEarly:HostPhase.Idle;
        if(bound&&(message||found==lastReady))return HostPhase.Ready;
        return now-new DateTime(found.StartUtc,DateTimeKind.Utc)<TimeSpan.FromMinutes(5)
            ?HostPhase.Starting:HostPhase.Running;
    }
    internal static HostStatus Read(AsaServer? known,int port,LocalServer? owner,LocalServer? ready)
    {
        var host=known==null?AsaServer.Find(SteamFiles.Libraries(SteamFiles.Root())):AsaServer.Read(known.Lib);
        var running=host?.Running();
        bool bound=false,message=false;
        if(running!=null){
            using var process=running.Open();
            bound=HasPort(running.Pid,port);
            if(bound&&running!=ready){
                var start=new DateTime(running.StartUtc,DateTimeKind.Utc);
                var now=DateTime.UtcNow;
                try{message=StartupSeen(host!.Root,start,now);}
                catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException){}
            }
            if(process.HasExited)running=null;
        }
        return new(host,running,PhaseFor(running,owner,ready,bound,message,DateTime.UtcNow));
    }
}

internal sealed partial class Launcher
{
    DispatcherTimer? hostWatch;
    LocalServer? readyAsa;
    void EndHostWatch()
    {
        hostWatch?.Stop();
        hostWatch=null;
    }
    // Only run while the visible server panel is open. Never redraw the edit fields on an ordinary tick.
    void WatchHost(Canvas panel,AsaServer? host,int port,Action<HostStatus> changed)
    {
        if(preview)return;
        EndHostWatch();
        var timer=hostWatch=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(2)};
        bool checking=false;
        async void Poll(object? sender,EventArgs args)
        {
            if(hostWatch!=timer||asaClosed){timer.Stop();return;}
            if(checking||current!=null)return;
            checking=true;
            try{
                var ours=launchedAsa;
                var ready=readyAsa;
                HostStatus next;
                try{next=await Task.Run(()=>HostStatus.Read(host,port,ours,ready));}
                catch(Exception e)when(e is IOException or InvalidDataException or InvalidOperationException or
                    ArgumentException or FormatException or UnauthorizedAccessException or Win32Exception or NotSupportedException){
                    if(hostWatch!=timer||asaClosed)return;
                    next=new(host,null,HostPhase.Unknown);
                }
                if(hostWatch!=timer||asaClosed||current!=null)return;
                if(next.Phase==HostPhase.Ready)readyAsa=next.Process;
                host=next.Host;
                changed(next);
            }finally{checking=false;}
        }
        timer.Tick+=Poll;
        panel.Unloaded+=(_,_)=>{if(hostWatch==timer)EndHostWatch();};
        timer.Start();
        Poll(null,EventArgs.Empty);
    }
}
