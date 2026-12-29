using ArkLite;
using System.IO;
using System.Text;
using System.Text.Json;

internal static partial class Program
{
    static void Check25(string root)
    {
        var fixture=Fixture(root);
        try{
            History25(fixture);
            Diagnosis25(fixture);
            Session25(fixture);
            Copies25(fixture);
            Switch25(fixture);
        }finally{EndFixture(root,fixture);}
        Console.WriteLine("PASS "+checks+" ARK Lite 2.5 assertions.");
    }
    static void History25(string root)
    {
        var lib=new Library(Path.Combine(root,"lib"));
        SpaceReport Scan(long n)=>new(13,1024,120+n,0){Groups=[
            new(Area.Base,"",40,5),new(Area.Maps,"Lost Island",36+n,2),
            new(Area.Maps,"",4,1),new(Area.Mods,"",30,3),new(Area.Saves,"",10,2)]};
        Assert(DiskLog.Load(lib).Samples.Length==0,"no fabricated scan before measuring");
        DiskLog.Record(lib,Scan(0) with{Skipped=1});
        Assert(!File.Exists(DiskLog.Location(lib)),"incomplete scan ignored");
        var previous=DiskLog.Record(lib,Scan(0),200,52).Samples[0];
        Assert(previous.SameGame(200,52)&&!previous.SameGame(201,52)&&!previous.SameGame(200,53),"expired reading after Steam or compression");
        var installed=new Installed(lib,"public",200,4,1024,new(){{346111,1}},"");
        long stamp=DiskPoint.Stamp(installed,52);
        Assert(stamp>DateTime.MaxValue.Ticks&&stamp!=DiskPoint.Stamp(installed with{BranchId="preaquatica"},52)&&
            stamp!=DiskPoint.Stamp(installed with{Depots=new(){{346111,1},{346114,2}}},52)&&
            stamp!=DiskPoint.Stamp(installed,53),"branch, map and compression changes invalidate the full disk measurement");
        Assert(DiskLog.Record(lib,Scan(0),installed.Build,stamp).Samples[0].SameGame(installed.Build,stamp),"v1 stamp survives history write");
        Assert(previous.Parts.SequenceEqual([40L,40,30,10])&&previous.Saved==904,"four comparable groups");
        var next=DiskLog.Record(lib,Scan(15)).Samples[0];
        Assert(next.DeltaMaps(previous).Single()==("Lost Island",15)&&previous.DeltaMaps(next).Single().Bytes==-15,"map delta both ways");
        Assert(!next.DeltaMaps(next).Any()&&next.Saved==889,"same sample and savings");
        for(int i=1;i<=14;i++)DiskLog.Record(lib,Scan(i));
        var log=DiskLog.Load(lib);
        Assert(log.Samples.Length==12&&log.Samples[0].Disk==134&&log.Samples[^1].Disk==123,"newest twelve first");
        Assert(!DiskPoint.From(Scan(0),DateTime.UtcNow).Maps.ContainsKey("personal"),"no paths");
        Assert(!File.ReadAllText(DiskLog.Location(lib)).Contains(root.Split('\\').Last()),"no install path in local history");
        Rejected(()=>DiskLog.Record(lib,Scan(0) with{OnDisk=555}),"wrong category total");
        Assert(!(next with{Maps=new(){{"Unknown Name",55}}}).Valid&&!(next with{Parts=[1]}).Valid,"untrusted history entries");
        File.WriteAllText(DiskLog.Location(lib),"{malformed}");
        Rejected(()=>DiskLog.Record(lib,Scan(10)),"corrupt history protected");
        Assert(File.ReadAllText(DiskLog.Location(lib))=="{malformed}","keep unreadable history");
    }
    static void Diagnosis25(string root)
    {
        string game=Path.Combine(root,"game"),saved=GameSettings.Saved(game);
        Assert(GameCrashes.Read(game,out bool error)==null&&!error,"missing logs safe");
        foreach(var (line,kind) in new (string,CrashKind)[]{
            ("Fatal error! Ran out of memory allocating 1",CrashKind.Memory),
            ("LowLevelFatalError Out of video memory trying to allocate",CrashKind.VideoMemory),
            ("Unreal Engine is exiting due to D3D device being lost",CrashKind.Display),
            ("Unhandled Exception: DXGI_ERROR_DEVICE_HUNG",CrashKind.Display),
            ("Fatal error! error_disk_full",CrashKind.Storage),
            (@"Fatal error! Can't find file ARK\ShooterGame\Content\Mods\1234",CrashKind.Mod),
            ("Unhandled exception: failed to load mod",CrashKind.Mod),
            ("Fatal error! Serialization error",CrashKind.Content),
            ("Exception_Access_Violation",CrashKind.Unknown)}){
            Assert(GameCrashes.Classify(line)==kind,"classify "+kind);
        }
        foreach(string normal in new[]{"LogInit: Display adapter normal","Warning: missing mods","Error: failed to load mod","Launch succeeded","A:\\Mods\\Example"}){
            Assert(GameCrashes.Classify(normal)==null,"no false crash prompt for "+normal);
        }
        var logs=Directory.CreateDirectory(Path.Combine(saved,"Logs")).FullName;
        File.WriteAllText(Path.Combine(logs,"ShooterGameServer.log"),"Fatal error");
        Assert(GameCrashes.Read(game,out _)==null,"skip dedicated server log");
        string path=Path.Combine(logs,"ShooterGame.log");
        File.WriteAllText(path,"Fatal error: disk full"+new string('Z',GameCrashes.Tail+512));
        Assert(GameCrashes.Read(game,out _)==null,"scan limited to log tail");
        File.AppendAllText(path,"\nFatal error! Out of video memory\nSecret=hidden");
        var hint=GameCrashes.Read(game,out _)!;
        Assert(hint.Kind==CrashKind.VideoMemory&&!JsonSerializer.Serialize(hint).Contains("hidden"),"no raw text in crash hint");
        Assert(hint.Fresh(hint.Utc.AddHours(2),0)&&!hint.Fresh(hint.Utc.AddHours(74),0)&&
               !hint.Fresh(hint.Utc,hint.Utc.Ticks)&&!hint.Fresh(hint.Utc.AddHours(-1),0),"age and dismissal");
        File.SetLastWriteTimeUtc(path,DateTime.UtcNow.AddDays(-1));
        var crashes=Directory.CreateDirectory(Path.Combine(saved,"Crashes","test")).FullName;
        File.WriteAllText(Path.Combine(crashes,"CrashContext.runtime-xml"),"<ErrorMessage>Ran out of memory</ErrorMessage>",Encoding.Unicode);
        Assert(GameCrashes.Read(game,out _)?.Kind==CrashKind.Memory,"newest UTF16 crash context");
        Assert(!new Readiness(null,null,null).Warn,"no guessing with missing metrics");
        Assert(!new Readiness(2L<<30,5L<<30,[]).Warn,"threshold boundaries");
        Assert(new Readiness(1,9L<<30,[]).LowRam&&new Readiness(8L<<30,1,[]).LowDisk,"low RAM and storage");
        string ini=GameSettings.UserFile(game,false);
        Directory.CreateDirectory(Path.GetDirectoryName(ini)!);
        File.WriteAllText(ini,"[ServerSettings]\r\nActiveMods=1234,5678\r\n");
        string mods=Workshop.InstalledFolder(game);
        Directory.CreateDirectory(Path.Combine(mods,"1234"));
        File.WriteAllText(Path.Combine(mods,"1234.mod"),"a");
        File.WriteAllText(Path.Combine(mods,"5678.mod"),"a");
        var state=Readiness.Check(game);
        Assert(state.Warn&&state.Missing!.SequenceEqual([5678UL]),"require both mod metadata and folder");
        Assert(Readiness.Check(game,[1234]).Missing is {Length:0},"server mod list takes precedence");
        File.WriteAllText(ini,"[ServerSettings]\r\nActiveMods=invalid");
        Assert(Readiness.Check(game).Missing==null,"no false mod warning for malformed INI");
        foreach(var language in L.All){
            L.Select(language.Id);L.Strict=true;
            foreach(var issue in Enum.GetValues<CrashKind>()){
                var words=new CrashHint(issue,DateTime.UtcNow).Explain();
                Assert(words.Title.Length>3&&words.Advice.Length>15,"local guidance "+issue+" "+language.Id);
            }
        }
        L.Select("ru");
    }
    static void Session25(string root)
    {
        var config=Path.Combine(root,"settings");
        Directory.CreateDirectory(config);
        var plan=ServerPlan.Default with{Save="TheIsland_02",Info=Together.Create() with{Mods=[1234]},SinglePlayer=true};
        var local=PlayTarget.Local(root,"TheIsland",plan.Save);
        Assert(local.Valid&&local.Find(root,[plan])==plan&&local.Find(root+"2",[plan])==null,"local key bound to server root");
        Assert(local.Find(root,[plan with{Save="Other"}])==null&&! (local with{Save=@"..\xx"}).Valid,"no default profile fallback");
        Assert(!(local with{Map=null}).Valid&&!(local with{Host="host"}).Valid,"invalid mixed local profile");
        var remote=PlayTarget.Remote("EXAMPLE.org",7777,27015,"North");
        Assert(remote.Valid&&remote.Host=="example.org"&&remote.Find(root,[plan])==null,"normalized last server endpoint");
        Assert(!(remote with{Query=65536}).Valid&&!(remote with{Port=65535}).Valid&&!(remote with{Host="host:21"}).Valid,"stored ports and host validated");
        Rejected(()=>PlayTarget.Remote("host?Password=test",7777,27015,"name"),"no command/credentials in endpoint");
        var game=new Installed(new Library(Path.Combine(config,"lib")),"preaquatica",10,4,10000,new(){{346111,1},{473857,2}},"358.25");
        string Solo(string folder,string name,DateTime utc){
            string path=Path.Combine(Directory.CreateDirectory(Path.Combine(GameSettings.Saved(game.Lib.Game),folder)).FullName,name);
            File.WriteAllText(path,"save");File.SetLastWriteTimeUtc(path,utc);return path;
        }
        var now=DateTime.UtcNow;
        Solo("SavedArks","TheIsland.ark",now.AddDays(-1));
        Solo("SavedArksLocal","TheIsland_save_old.ark",now.AddDays(-1));
        Solo("RagnarokSavedArksLocal","Ragnarok.ark",now.AddDays(-1));
        Assert(LocalMap.Find(game)==null,"exclude dedicated, extra and uninstalled map saves");
        Solo("Gen2SavedArksLocal","Gen2.ark",now.AddDays(-5));
        Assert(LocalMap.Find(game)?.World.Code=="Gen2","per-map folder");
        Solo("SavedArksLocal","TheIsland.ark",now.AddDays(-2));
        Assert(LocalMap.Find(game)?.World.Code=="TheIsland","most recent installed local world");
        string old=Path.Combine(config,"workspace-v24.json");
        File.WriteAllText(old,"{\"Motion\":false,\"Snapshots\":true,\"Language\":\"uk\"}");
        Assert(Launcher.WorkspacePath(config)==old,"2.4 workspace selected");
        var legacy=LocalStore.Read<WorkspaceOptions>(old);
        Assert(!legacy.Motion&&legacy.Language=="uk"&&legacy.Retention==null&&legacy.Recent==null&&legacy.NotifyReleases,"retain legacy non-pruning backups");
        string next=Path.Combine(config,"workspace-v25.json");
        LocalStore.Save(next,legacy with{Recent=remote,Retention=new()});
        var saved=LocalStore.Read<WorkspaceOptions>(Launcher.WorkspacePath(config));
        Assert(saved.Recent==remote&&saved.Retention==new AutoPolicy(5,10)&&LocalStore.Read<WorkspaceOptions>(old)==legacy,"rollback keeps legacy workspace intact");
        for(int i=0;i<RateDraft.Names.Length;i++){
            var draft=new RateDraft(plan);draft.Preset(i);var host=draft.Build().Checked();
            Assert(draft.Selected==i&&host.Save==plan.Save&&host.Info.Mods.SequenceEqual([1234UL])&&host.SinglePlayer==true,"preset scope "+i);
            Assert(host.Rates.Values().SequenceEqual(RateDraft.Presets[i]),"preset values "+i);
            draft.Set(0,8.5m);Assert(draft.Selected==-1&&draft.Build().Rates.Xp==8.5m,"preset still editable "+i);
        }
        Assert(RateDraft.Names.Length==5,"four presets plus stock");
    }
}
