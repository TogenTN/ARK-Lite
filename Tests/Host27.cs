using ArkLite;
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

// Optional loopback integration test. All binaries and files are private fixtures.
// Never run against a real server or while inspecting an installed game.
internal static partial class Program
{
    const string CheckMarker="ARKLITE_SERVER_FIXTURE";
    static async Task<int> HostStub27(string[] args)
    {
        var marker=Environment.GetEnvironmentVariable(CheckMarker);
        if(!Guid.TryParseExact(marker,"N",out _)||!Path.GetFullPath(Environment.CurrentDirectory)
              .Contains(@"\ase-two-"+marker+@"\",StringComparison.OrdinalIgnoreCase)
              ||!StringComparer.OrdinalIgnoreCase.Equals(Environment.CurrentDirectory,Path.GetDirectoryName(Environment.ProcessPath)))return 31;
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var ct=timeout.Token;
        using var listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start();
        File.WriteAllText("args.json",JsonSerializer.Serialize(args));
        File.WriteAllText("port.tmp",((IPEndPoint)listener.LocalEndpoint).Port.ToString());
        File.Move("port.tmp","port.ready");
        foreach(var command in new[]{"SaveWorld","DoExit"}){
            using var client=await listener.AcceptTcpClientAsync(ct);
            var stream=client.GetStream();
            for(int step=0;step<2;step++){
                byte[] header=new byte[4];
                await stream.ReadExactlyAsync(header,ct);
                int length=BinaryPrimitives.ReadInt32LittleEndian(header);
                if(length is <10 or >128)return 32;
                byte[] packet=new byte[length];
                await stream.ReadExactlyAsync(packet,ct);
                int id=BinaryPrimitives.ReadInt32LittleEndian(packet);
                if(id!=101+step||BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(4))!=(step==0?3:2)
                    ||Encoding.UTF8.GetString(packet,8,length-10)!=(step==0?"loopback-test":command))return 33;
                if(step==1)File.AppendAllLines("events.txt",[command]);
                if(step==1&&command=="SaveWorld")File.WriteAllBytes("test-world.ark",new byte[16384]);
                if(step==1&&command=="DoExit")return 0; // server exited before acknowledging the request
                byte[] response=new byte[14];
                BinaryPrimitives.WriteInt32LittleEndian(response,10);
                BinaryPrimitives.WriteInt32LittleEndian(response.AsSpan(4),id);
                BinaryPrimitives.WriteInt32LittleEndian(response.AsSpan(8),step==0?2:0);
                await stream.WriteAsync(response,ct);
            }
        }
        return 34;
    }
    static async Task Host27(string root)
    {
        if(AsaInstall.Active())throw new InvalidOperationException("Run the fixture while the client and server are closed.");
        using var x=new Case27(root);
        var game=AsaInstall.Read(x.Lib)!;
        using var job=new Job(_=>{});
        var server=Path.Combine(x.Lib.Apps,"common",AsaServer.Folder);
        var binary=Path.Combine(server,AsaServer.Binary);
        var bin=Path.GetDirectoryName(binary)!;
        Directory.CreateDirectory(bin);
        File.Copy(Path.Combine(AppContext.BaseDirectory,"Tests.exe"),binary);
        foreach(var f in Directory.EnumerateFiles(AppContext.BaseDirectory).Where(n=>n.EndsWith(".dll")||
            Path.GetFileName(n) is "Tests.deps.json" or "Tests.runtimeconfig.json"))
            File.Copy(f,Path.Combine(bin,Path.GetFileName(f)));
        File.WriteAllText(Path.Combine(x.Lib.Apps,"appmanifest_2430930.acf"),
            "\"AppState\" { \"appid\" \"2430930\" \"installdir\" \""+AsaServer.Folder+"\" \"StateFlags\" \"4\" \"buildid\" \"201\" }");
        var host=AsaServer.Read(x.Lib)!;
        Assert(host.Ready&&host.Running()==null,"isolated server installation");
        int port;
        using(var reserve=new UdpClient(new IPEndPoint(IPAddress.Loopback,0))){
            port=((IPEndPoint)reserve.Client.LocalEndPoint!).Port;
            if(port==65535)port--;
            var collision=AsaProfile.Initial with{Port=port};
            Rejected(()=>host.Preflight(game,collision),"busy game port");
        }
        var profile=AsaProfile.Initial with{Name="North beach",Map=2827030,Port=port,Slots=15,Mods=[17,100]};
        var settings=GameSettings.UserFile(host.Root,true);
        Directory.CreateDirectory(Path.GetDirectoryName(settings)!);
        File.WriteAllLines(settings,["[ServerSettings]","RCONEnabled=True"]);
        Rejected(()=>host.Preflight(game,profile),"RCON cannot run without an administrator password");
        File.AppendAllLines(settings,["ServerAdminPassword=loopback-test"]);
        host.Preflight(game,profile);
        var start=host.StartInfo(profile);
        start.CreateNoWindow=true;
        start.Environment[CheckMarker]=Path.GetFileName(x.Lib.Root)[8..];
        using var locked=SingleFile.OpenStable(host.Executable);
        using var process=Process.Start(start)??throw new IOException();
        try{
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));
            string ready=Path.Combine(bin,"port.ready");
            while(!File.Exists(ready)&&!process.HasExited)await Task.Delay(50,timeout.Token);
            if(process.HasExited)throw new IOException("Child exit "+process.ExitCode);
            var local=host.Running();
            Assert(GameActivity.TryRead(out var active)&&active.AsaServer&&active.Ascended,"active local test host is detected by one process snapshot");
            Assert(local!=null&&local.Pid==process.Id&&local.Exe==host.Executable,"recognize the exact process");
            var actual=JsonSerializer.Deserialize<string[]>(File.ReadAllText(Path.Combine(bin,"args.json")))!;
            Assert(actual.SequenceEqual(profile.Arguments()),"server sees map, session name, port, slots and ordered mods");
            int console=int.Parse(File.ReadAllText(ready));
            Assert(ConsoleRcon.OwnsPort(console,process.Id),"correct loopback owner");
            Rejected(()=>host.Preflight(game,profile),"duplicate start stopped");
            Rejected(()=>{using var p=(local! with{StartUtc=local.StartUtc-1}).Open();},"reused process ID");
            await HostActions.Stop(local!,null,console,"loopback-test",job,Path.Combine(bin,"test-world.ark"));
            Assert(process.HasExited&&process.ExitCode==0&&host.Running()==null,"orderly exit");
            Assert(File.ReadAllLines(Path.Combine(bin,"events.txt")).SequenceEqual(["SaveWorld","DoExit"]),"world saved before shutdown");
        }finally{
            // The child times out on its own, even if a check fails.
            if(!process.HasExited)await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
        }
        Console.WriteLine($"PASS {checks} isolated server startup and shutdown checks");
    }
}
