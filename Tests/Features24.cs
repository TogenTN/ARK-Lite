using System.IO;
using System.Net;
using System.Text.Json;
using ArkLite;
internal static partial class Program
{
    static void Lobby24(string folder)
    {
        var lib=new Library(folder);
        var game=new Installed(lib,"preaquatica",123,4,1000000,new(){{Catalog.Base,1}},"358.25");
        var chosen=Together.Create() with{Mods=[987,456,123],Build=123};
        var lobby=LobbyStatus.Share(chosen,game,true);
        Assert(lobby.Allowed&&lobby.AsProfile().Mods.SequenceEqual(chosen.Mods),"mod order");
        Assert(!new FriendStatus(Mood.Away,null,lobby).Allowed,"offline state cannot be published");
        Assert(!JsonSerializer.Serialize(FriendStatus.Default,LocalStore.Json).Contains("Lobby"),"2.3-compatible serialized presence");
        Assert(LobbyStatus.Share(Together.Create(),game,true).Allowed,"no mod profile");
        Assert(!(lobby with{Count=2}).Allowed&&!(lobby with{Count=1,Mods="42,42"}).Allowed,"count and duplicates");
        foreach(string bad in new[]{"0","-7","1,2,2","0001","1;2;3","1,2,3\n","steam://openurl/","18446744073709551615"})
            Assert(!(lobby with{Mods=bad}).Allowed,"invalid mod data");
        Assert(!(lobby with{Version="build\\path"}).Allowed&&!(lobby with{Map="Custom"}).Allowed,"unrecognised build and map");
        var many=chosen with{Mods=Enumerable.Range(1,200).Select(x=>(ulong)x).ToArray()};
        var big=LobbyStatus.Share(many,game,true);
        Assert(big.Allowed&&!big.Complete&&big.Mods==""&&big.Count==200,"send only count for large profiles");
        Rejected(()=>big.AsProfile(),"no partial profile");
        var max=lobby with{Count=20,Mods=string.Join(",",Enumerable.Range(1,20).Select(i=>9999999999999999999UL-(ulong)i)),Version="12345678.12345678"};
        var frame=new FriendFrame(Guid.NewGuid(),new string('界',24),Status:new(Mood.Hosting,new("ScorchedEarth_P",65534,65533),max));
        var payload=FriendPackets.Seal(IPAddress.Loopback,IPAddress.Parse("127.0.0.2"),FriendAction.Answer,frame,new byte[32]);
        Assert(payload.Length<=FriendPackets.Max&&FriendPackets.Read(payload,FriendAction.Answer,new byte[32])==frame,"largest valid lobby fits presence packet");
        var sync=SyncList.Compare([987,456,123,456],[888,456]);
        Assert(sync.Needed.SequenceEqual(chosen.Mods)&&sync.Missing.SequenceEqual(new ulong[]{987,123}),"missing only, in order");
        Rejected(()=>SyncList.Compare([0],[]),"no zero mod IDs");
        var people=ServerMenu.Players("0. A, B, 76561198000000001\r\n1. duplicate, 76561198000000001\n2. C, 76561198000000002\n0. Broken, 29");
        Assert(people.Length==2&&people[0].Name=="A, B","parse RCON names and unique Steam IDs");
        foreach(var allowed in new[]{"SetTimeOfDay 06:00:00","CE start_rain","CE stop_rain","CE start_sandstorm","CE stop_sandstorm","KickPlayer 76561198000000001"}){
            Assert(ConsoleRcon.Allowed(allowed,panel:true)==allowed,"panel command "+allowed);
            Rejected(()=>ConsoleRcon.Allowed(allowed),"panel-only command");
        }
        foreach(string bad in new[]{"KickPlayer 12","KickPlayer 76561198000000001|DoExit","SetTimeOfDay 99:00:00","CE unknown","DoExit","CE start_rain; quit","CE start_rain\nsave"})
            Rejected(()=>ConsoleRcon.Allowed(bad,panel:true),"invalid panel input");
        var old=JsonSerializer.Deserialize<WorkspaceOptions>("{\"Language\":\"uk\",\"Audio\":true}",LocalStore.Json);
        Assert(old is {Language:"uk",Audio:true,Started:null,NotifyReleases:true},"2.3 settings migration");
    }

    static void Bench24(string folder)
    {
        var frames=new FrameTimes(37);
        frames.Add("Application,ProcessID,SwapChainAddress,MsBetweenPresents");
        frames.Add("ShooterGame.exe,37,0x1,NaN");
        frames.Add("ShooterGame.exe,37,0x1,-1");
        for(int i=0;i<100;i++)frames.Add("ShooterGame.exe,37,0x2,200");
        Assert(frames.Average()==5,"valid slow frame times");
        for(int i=0;i<2000;i++){
            frames.Add("unrelated.exe,17,0x9,77");
            frames.Add("ShooterGame.exe,37,0x1,"+(i%2==0?"20":"10"));
        }
        Assert(Math.Abs(frames.Average()!.Value-1000d/15)<.00001,"dominant swapchain rate, not average of instantaneous FPS");
        Assert(new FrameTimes(99).Average()==null,"unknown FPS stays blank");
        var game=new Installed(new(folder),"preaquatica",123,4,100,new(){{Catalog.Base,1}},"358.25");
        var sample=new BenchSample("TheIsland","preaquatica",123,"358.25",new string('A',64),BenchSample.ModSet([987,123]),DateTime.UtcNow,23,1000000000,10000000000,null,false);
        var pair=new BenchPair().Put(sample,false).Put(sample with{Disk=5555555555},true);
        Assert(pair.Match&&BenchmarkCard.Values(sample)[2]=="—","before and after, missing FPS");
        Assert(!pair.Put(sample with{Graphics=""},true).Match&&!pair.Put(sample with{Map="Ragnarok"},true).Match&&
            !pair.Put(sample with{Build=555},true).Match&&!pair.Put(sample with{Mods=BenchSample.ModSet([])},true).Match,"different conditions flagged");
        pair.Save(game);
        Assert(BenchPair.Load(game)==pair,"persist report");
        var application=ArkLite.Program.CreateApp();
        byte[] png=BenchmarkCard.Png(pair,true);
        Assert(png.Length>10000&&png[0]==137&&png[1]==80&&png[2]==78&&png[3]==71,"PNG comparison export");
        application.Shutdown();
    }
}
