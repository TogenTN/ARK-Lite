using ArkLite;
using System.IO;
using System.Net;
using System.Net.Sockets;

internal static partial class Program
{
    static async Task SaveOnStop28(string root)
    {
        L.Strict=true;
        using var x=new Case27(root);
        var host=new AsaServer(x.Lib,4,201,0,false,true);
        var file=WorldWrite.Ascended(host,AsaInstall.Base);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string other=Path.Combine(Path.GetDirectoryName(file)!,"TheCenter_WP.ark");
        int saves=0,exits=0;
        Action? beforeExit=null;
        var data=new byte[16384];
        void Write(string path){
            File.WriteAllBytes(path,data);
            File.SetLastWriteTimeUtc(path,DateTime.UtcNow.AddSeconds(-20));
        }
        async Task TrySave(Func<CancellationToken,Task<string>> response,bool expected,string why,CancellationToken token=default){
            int called=exits;
            bool rejected=false;
            try{
                await WorldWrite.SaveThenExit(file,async ct=>{saves++;return await response(ct);},
                    ct=>{ct.ThrowIfCancellationRequested();beforeExit?.Invoke();exits++;return Task.CompletedTask;},()=>{},token,expected?8000:480,65);
            }catch(Exception e)when(e is IOException or InvalidDataException or OperationCanceledException or UnauthorizedAccessException){if(expected)throw;rejected=true;}
            Assert(exits-called==(expected?1:0)&&expected!=rejected,why);
        }
        Task<string> Ok()=>Task.FromResult("World Saved");
        await TrySave(_=>Ok(),false,"no file despite success reply");
        Write(file);
        await TrySave(_=>Ok(),false,"unmodified world despite success reply");
        await TrySave(_=>{File.WriteAllBytes(other,data);return Ok();},false,"another map");
        await TrySave(_=>{File.WriteAllBytes(file+".bak",data);return Ok();},false,"backup is not a world");
        await TrySave(_=>{File.WriteAllBytes(file,data);File.SetLastWriteTimeUtc(file,DateTime.UtcNow.AddSeconds(-8));return Ok();},false,"restored file predates request");
        await TrySave(_=>{File.WriteAllBytes(file,[]);return Ok();},false,"empty file");
        await TrySave(_=>{File.WriteAllBytes(file,new byte[128]);return Ok();},false,"partial header");
        Write(file);
        await TrySave(_=>{File.WriteAllBytes(file,data);return Task.FromResult("Error: failed to save");},false,"RCON rejection");
        await TrySave(_=>throw new IOException("synthetic disk full"),false,"I/O error");
        await TrySave(_=>throw new UnauthorizedAccessException(),false,"no permission");
        using(var stop=new CancellationTokenSource()){
            Write(file);
            await TrySave(_=>{File.WriteAllBytes(file,data);stop.Cancel();return Ok();},false,"cancel after response",stop.Token);
            int count=saves;
            await TrySave(_=>Ok(),false,"cancel before save",stop.Token);
            Assert(saves==count,"cancelled before sending any command");
        }
        Write(file);
        // A fresh timestamp alone must not pass while a writer is still open.
        FileStream? held=null;
        try{
            await TrySave(_=>{
                File.WriteAllBytes(file,data);
                held=new FileStream(file,FileMode.Open,FileAccess.Write,FileShare.Read);
                return Ok();
            },false,"active writer blocks exit even with a fresh timestamp");
        }finally{held?.Dispose();}
        Write(file);
        beforeExit=()=>{
            using var final=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.None);
            Assert(final.Length==2*data.Length,"all writes complete and file closed at DoExit");
        };
        Task delayed=Task.CompletedTask;
        await TrySave(_=>{
            delayed=Task.Run(async()=>{
                await Task.Delay(60);
                using var output=new FileStream(file,FileMode.Create,FileAccess.Write,FileShare.None);
                await output.WriteAsync(data);
                await Task.Delay(135);
                await output.WriteAsync(data);
                output.Flush(true);
            });
            return Ok();
        },true,"slow writer finishes after the RCON acknowledgment");
        await delayed;
        beforeExit=null;
        Write(file);
        await TrySave(_=>{File.WriteAllBytes(file,data);return Ok();},true,"same size with new timestamp");
        Assert(exits==2,"only two successful exits");
        var ini=GameSettings.UserFile(host.Root,true);
        Directory.CreateDirectory(Path.GetDirectoryName(ini)!);
        int PickPort(){
            using var free=new TcpListener(IPAddress.Loopback,0);free.Start();
            return ((IPEndPoint)free.LocalEndpoint).Port;
        }
        int port=PickPort();
        var player="JoinOnly_298";
        void Settings(string admin,bool rcon=false){
            File.WriteAllLines(ini,["[ServerSettings]","RCONEnabled="+rcon,"ServerPassword="+player,
                "ServerAdminPassword="+admin,"RCONPort="+port,"XPMultiplier=2.5"]);
        }
        Settings("");
        var profile=AsaProfile.Initial;
        var doc=new IniDoc(ini);
        var session=AsaSaveSession.Prepare(host,profile,true,false,doc);
        const string section=GameSettings.ServerSection;
        var password=doc.Get(section,"ServerAdminPassword")!;
        Assert(session.AutoSave&&session.Managed&&session.ConsolePort==port&&AsaSaveSession.Enabled(doc),"opted in on a new host");
        Assert(password.Length==40&&password!=player&&doc.Get(section,"ServerPassword")==player,"random private admin password");
        Assert(doc.Get(section,"XPMultiplier")=="2.5"&&!File.ReadAllText(ini).Contains(password),"no premature changes");
        var local=new LocalServer(23,DateTime.UtcNow.Ticks,host.Executable);
        var record=session.StartedOn(host,local);
        record.Remember(host);
        string receipt=File.ReadAllText(AsaSaveSession.PathFor(host));
        Assert(!receipt.Contains(password)&&!receipt.Contains(player)&&!receipt.Contains(host.Root),"no keys or path in the receipt");
        Assert(AsaSaveSession.Load(host)==record&&record.Matches(host,local),"reopen launcher");
        Assert(!record.Matches(host,local with{StartUtc=local.StartUtc+1})&&!record.Matches(host,local with{Exe="another.exe"})
            &&!record.Matches(host,local with{Pid=24}),"PID reuse and unrelated process");
        Assert(!profile.Arguments().Any(a=>a.Contains(password)||a.Contains(player)),"no keys on command line");
        IniDoc.Commit("fixture",doc);
        var check=new IniDoc(ini);
        var next=AsaSaveSession.Prepare(host,profile,true,false,check);
        Assert(next.Managed&&check.Get(section,"ServerAdminPassword")==password,"do not rotate when relaunching");
        var disabled=AsaSaveSession.Prepare(host,profile,false,false,check);
        disabled.StartedOn(host,local with{Pid=25}).Remember(host);
        Assert(AsaSaveSession.Load(host) is {Managed:false,AutoSave:false},"opt-out persists for the next run");
        Assert(!AsaSaveSession.Enabled(check)&&check.Get(section,"ServerAdminPassword")==password,"turn off managed console without deleting key");
        Settings("existing-admin-secret",true);
        var existing=new IniDoc(ini);
        var manual=AsaSaveSession.Prepare(host,profile,true,false,existing);
        Assert(!manual.Managed&&existing.Get(section,"ServerAdminPassword")=="existing-admin-secret","preserve existing RCON");
        AsaSaveSession.SetUp(existing,false,false,7777,manual);
        Assert(AsaSaveSession.Enabled(existing),"manual RCON stays on when opting out");
        Settings("short");
        Rejected(()=>AsaSaveSession.Prepare(host,profile,true,false,new IniDoc(ini)),"never silently replace an existing weak password");
        Settings(player);
        Rejected(()=>AsaSaveSession.Prepare(host,profile,true,false,new IniDoc(ini)),"no shared join password");
        var approved=new IniDoc(ini);
        AsaSaveSession.Prepare(host,profile,true,true,approved);
        Assert(approved.Get(section,"ServerAdminPassword") is {Length:40}&&approved.Get(section,"ServerPassword")==player,"explicit administrator password replacement");
        using(var busy=new TcpListener(IPAddress.Loopback,0)){
            busy.Start();
            port=((IPEndPoint)busy.LocalEndpoint).Port;
            Settings("");
            Rejected(()=>AsaSaveSession.Prepare(host,profile,true,false,new IniDoc(ini)),"busy TCP port");
        }
        File.WriteAllText(AsaSaveSession.PathFor(host),"{");
        Assert(AsaSaveSession.Load(host)==null,"corrupt session grants no permission");
        Console.WriteLine($"PASS {checks} save verification, cancellation, privacy and RCON consent checks");
    }
}
