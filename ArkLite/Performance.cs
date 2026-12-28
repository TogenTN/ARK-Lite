using System.Text.RegularExpressions;
using Microsoft.Win32;
namespace ArkLite;

internal sealed record GraphicsCard(string Name,long Bytes);
internal sealed record Machine(string Cpu,int Threads,long Ram,GraphicsCard Gpu)
{
    internal static Machine Read()
    {
        string cpu=L.S("Процессор");
        try{cpu=Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0","ProcessorNameString",L.S("Процессор"))?.ToString()?.Trim()??cpu;}catch(Exception){}
        return new(cpu,Environment.ProcessorCount,LiveMeter.Memory().Total,Adapters.Best());
    }
}
internal static class Adapters
{
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Desc {
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string Name;
        public uint Vendor,Device,Sub,Rev;
        public nuint Video,System,Shared;public long Luid;public uint Flags;
    }
    [DllImport("dxgi.dll",ExactSpelling=true)]
    static extern int CreateDXGIFactory1(ref Guid id,out IntPtr factory);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int EnumAdapter(IntPtr self,uint index,out IntPtr adapter);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int GetDesc(IntPtr self,out Desc desc);
    static T Virtual<T>(IntPtr obj,int slot) where T:Delegate=>Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj),slot*IntPtr.Size));
    internal static GraphicsCard Best()
    {
        var best=new GraphicsCard(L.S("Видеокарта не определена"),0L);
        try{
            var id=new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
            if(CreateDXGIFactory1(ref id,out var dx)<0||dx==IntPtr.Zero)return best;
            try{
                var next=Virtual<EnumAdapter>(dx,12); // IDXGIFactory1::EnumAdapters1
                for(uint i=0;i<32;i++){
                    if(next(dx,i,out var device)<0||device==IntPtr.Zero)break;
                    try{
                        if(Virtual<GetDesc>(device,10)(device,out var desc)>=0&&(desc.Flags&2)==0&&(long)desc.Video>=best.Bytes)
                            best=new(desc.Name.Trim(),(long)desc.Video);
                    }finally{Marshal.Release(device);}
                }
            }finally{Marshal.Release(dx);}
        }catch(Exception e)when(e is DllNotFoundException or EntryPointNotFoundException or COMException){}
        return best;
    }
}
internal record Utilization(double? Cpu,double? Gpu,long RamUsed,long RamWhole,long ArkRam,long ServerRam,double? ServerCpu,int Servers)
{
    internal double Ram=>RamWhole==0?0:100.0*RamUsed/RamWhole;
}
internal sealed class LiveMeter:IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct MemoryInfo {public uint Size,Load;public ulong Total,Avail,Page,FreePage,Virt,FreeVirt,Extended;}
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool GlobalMemoryStatusEx(ref MemoryInfo info);
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool GetSystemTimes(out long idle,out long os,out long user);
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)]static extern uint PdhOpenQueryW(string? data,UIntPtr user,out IntPtr query);
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)]static extern uint PdhAddEnglishCounterW(IntPtr query,string name,UIntPtr user,out IntPtr counter);
    [DllImport("pdh.dll")]static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)]static extern uint PdhGetFormattedCounterArrayW(IntPtr counter,uint form,ref uint size,out uint count,IntPtr data);
    [DllImport("pdh.dll")]static extern uint PdhCloseQuery(IntPtr query);
    [StructLayout(LayoutKind.Sequential)]struct PDHRow {public IntPtr Name;public uint Status;public double Value;}
    IntPtr query,counter;
    long idleOld,cpuOld,serverTime,wall;
    readonly object gate=new();bool disposed;
    internal LiveMeter()
    {
        try{
            if(PdhOpenQueryW(null,0,out query)==0&&PdhAddEnglishCounterW(query,@"\GPU Engine(*)\Utilization Percentage",0,out counter)==0)PdhCollectQueryData(query);
        }catch(Exception e)when(e is DllNotFoundException or EntryPointNotFoundException){counter=IntPtr.Zero;}
    }
    internal static (long Total,long Used) Memory(){
        var info=new MemoryInfo{Size=(uint)Marshal.SizeOf<MemoryInfo>()};
        return GlobalMemoryStatusEx(ref info)?((long)info.Total,(long)(info.Total-info.Avail)):(0,0);
    }
    double? Gpu()
    {
        if(counter==IntPtr.Zero||PdhCollectQueryData(query)!=0)return null;
        uint size=0;
        const uint fmt=0x200;
        PdhGetFormattedCounterArrayW(counter,fmt,ref size,out _,IntPtr.Zero);
        if(size==0||size>32*1024*1024)return null;
        IntPtr block=Marshal.AllocHGlobal((int)size);
        try{
            int stride=Marshal.SizeOf<PDHRow>();
            if(PdhGetFormattedCounterArrayW(counter,fmt,ref size,out uint n,block)!=0||n>size/stride)return null;
            var engines=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
            for(int i=0;i<n;i++){
                var r=Marshal.PtrToStructure<PDHRow>(block+i*stride);
                if(r.Status>1||!double.IsFinite(r.Value)||r.Name==IntPtr.Zero)continue;
                string? name=Marshal.PtrToStringUni(r.Name);
                if(name==null||!name.Contains("engtype_3D",StringComparison.OrdinalIgnoreCase))continue;
                int luid=name.IndexOf("luid_",StringComparison.OrdinalIgnoreCase);if(luid<0)continue;
                string key=name[luid..].Split('#')[0];
                engines[key]=engines.GetValueOrDefault(key)+r.Value;
            }
            return engines.Count==0?null:Math.Clamp(engines.Values.Max(),0,100);
        }finally{Marshal.FreeHGlobal(block);}
    }
    static (int Count,long Bytes,long Ticks) ProcessData(string name){
        long ram=0,time=0;int count=0;
        foreach(var p in Process.GetProcessesByName(name))using(p){
            try{count++;ram+=p.WorkingSet64;time+=p.TotalProcessorTime.Ticks;}
            catch(Exception e)when(e is Win32Exception or InvalidOperationException or NotSupportedException){}
        }
        return (count,ram,time);
    }
    internal Utilization Read()
    {
        lock(gate){
            if(disposed)throw new ObjectDisposedException(nameof(LiveMeter));
            double? cpu=null,srv=null;
            if(GetSystemTimes(out var idle,out var os,out var user)){
                long total=os+user;
                if(cpuOld>0&&total>cpuOld)cpu=Math.Clamp(100.0*(1-(idle-idleOld)/(double)(total-cpuOld)),0,100);
                cpuOld=total;idleOld=idle;
            }
            var ram=Memory();var game=ProcessData("ShooterGame");var server=ProcessData("ShooterGameServer");
            var now=Environment.TickCount64;
            if(wall!=0&&now>wall&&server.Ticks>=serverTime&&serverTime>0)
                srv=Math.Clamp((server.Ticks-serverTime)/(100.0*(now-wall)*Environment.ProcessorCount),0,100);
            wall=now;serverTime=server.Ticks;
            return new(cpu,Gpu(),ram.Used,ram.Total,game.Bytes,server.Bytes,srv,server.Count);
        }
    }
    public void Dispose(){lock(gate){if(!disposed&&query!=IntPtr.Zero)PdhCloseQuery(query);disposed=true;}}
}

internal sealed record VideoPreset(string Title,string Detail,int Scale,int Distance,int AA,int Shadow,int Post,int Texture,int Effects,int Sky,int Ground,int Light)
{
    internal static VideoPreset[] All=>[
        new(L.S("Больше FPS"),L.S("Низкие тени и эффекты, масштаб 75%"),75,1,1,0,0,1,0,0,0,0),
        new(L.S("Баланс"),L.S("Средняя детализация, масштаб 90%"),90,2,2,1,1,2,1,1,1,1),
        new(L.S("Качество"),L.S("Полное разрешение и высокая детализация"),100,3,3,2,2,3,2,2,2,2)];
    internal static int Recommend(Machine pc)
    {
        int score=pc.Ram<12*Storage.GiB||pc.Gpu.Bytes<4*Storage.GiB||pc.Threads<6?0:
            pc.Ram>=23*Storage.GiB&&pc.Gpu.Bytes>=8*Storage.GiB&&pc.Threads>=12?2:1;
        return score;
    }
    internal IniEdit[] Values()
    {
        string[] names=["Resolution","ViewDistance","AntiAliasing","Shadow","PostProcess","Texture","Effects","TrueSky","GroundClutter","IBL"];
        int[] values=[Scale,Distance,AA,Shadow,Post,Texture,Effects,Sky,Ground,Light];
        return names.Select((s,i)=>new IniEdit("ScalabilityGroups","sg."+s+"Quality",values[i].ToString())).ToArray();
    }
    internal static string Fingerprint(string root)
    {
        var file=GameSettings.UserFile(root,false);
        if(!File.Exists(file))return "";
        var doc=new IniDoc(file);
        string[] screen=["ResolutionSizeX","ResolutionSizeY","FullscreenMode","bUseVSync","FrameRateLimit"];
        var values=All[0].Values().Select(e=>doc.Get(e.Section,e.Key)??"-")
            .Concat(screen.Select(k=>doc.Get("/Script/ShooterGame.ShooterGameUserSettings",k)??"-"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("|",values))));
    }
    internal static int Active(string root)
    {
        var cfg=GameSettings.UserFile(root,false);
        if(!File.Exists(cfg))return -1;
        var doc=new IniDoc(cfg);
        return Array.FindIndex(All,p=>p.Values().All(e=>
            decimal.TryParse(doc.Get(e.Section,e.Key),NumberStyles.Float,CultureInfo.InvariantCulture,out decimal value)&&
            decimal.Parse(e.Value!,CultureInfo.InvariantCulture)==value));
    }
    internal static string? LastBackup(string root)
    {
        string cfg=GameSettings.UserFile(root,false),folder=Path.GetDirectoryName(cfg)!;
        PathRules.CheckNoLinks(folder);
        if(!Directory.Exists(folder))return null;
        return Directory.EnumerateFiles(folder,Path.GetFileName(cfg)+".arklite-video-*.bak").OrderByDescending(p=>p,StringComparer.Ordinal).FirstOrDefault();
    }
    internal static void Set(string root,VideoPreset? selected)
    {
        if(SteamFiles.Running("ShooterGame")||SteamFiles.Running("ShooterGame_BE"))throw new IOException(L.S("Сначала закрой ARK."));
        var path=GameSettings.UserFile(root,false);
        if(!File.Exists(path))throw new IOException(L.S("Запусти ARK хотя бы раз, сохрани настройки графики и выйди из игры."));
        var doc=new IniDoc(path);IniEdit[] edits;
        if(selected==null){
            var old=new IniDoc(LastBackup(root)??throw new IOException(L.S("Нет резервной копии настроек графики.")));
            edits=All[0].Values().Select(e=>e with {Value=old.Get(e.Section,e.Key)}).ToArray();
        }else edits=selected.Values();
        foreach(var field in edits)doc.Change(field);
        IniDoc.Commit(selected==null?"undo":"video",doc);
    }
}
