using ArkLite;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
internal static partial class Program
{
    static void RealRead21(string steam)
    {
        var app=SteamFiles.Libraries(steam).Select(Installed.Read).First(x=>x?.Complete==true)!;
        var root=app.Lib.Game;
        var initial=GameSettings.FromGame(root,app);
        var (plan,source)=LocalProfile.Suggest(root,initial);
        var network=RadminStatus.Read();
        var imported=source!=null;
        var world=File.Exists(Path.Combine(GameSettings.Saved(root),plan.Save,plan.Info.Map+".ark"));
        var stamp=LocalProfile.Stamp(root,plan);
        Console.WriteLine($"Suggestion read only: BAT={imported}, world exists={world}, NO-BE={plan.NoBE}, ports={plan.Info.GamePort}/{plan.Info.QueryPort}, configuration stamp={stamp.Length==64}, custom rate count={plan.Tweaks?.Count}, adapter={network.Found}, unique={network.Unique!=null}");
        var p=plan.Info with{Address="192.0.2.17"};
        var invite=PlayAddress.Parse(PlayAddress.Invite(p));
        Assert(invite.Full?.Mods.SequenceEqual(p.Mods)==true,"real settings invite dry run");
        Assert(plan.Info.Map==invite.Full!.Map&&plan.Info.Version==invite.Full.Version,"world version");
        Assert(WorldRates.Items.Length==42,"editor");
        Assert(plan.Arguments().All(a=>!a.Contains("Password=",StringComparison.OrdinalIgnoreCase)),"no password in args");
        if(imported)Assert(world,"existing save chosen");
        Console.WriteLine($"PASS {checks} local read-only assertions. No launch or network probe.");
    }
    static async Task Check21(string root)
    {
        string folder=Fixture(root);
        try{
            var game=new Library(folder);
            Directory.CreateDirectory(game.Apps);
            Directory.CreateDirectory(GameSettings.Config(game.Game,true));
            Directory.CreateDirectory(Path.GetDirectoryName(GameSettings.Exe(game.Game))!);
            var exe=GameSettings.Exe(game.Game);
            File.WriteAllText(exe,"not an executable");
            File.WriteAllText(GameSettings.UserFile(game.Game,true),"[ServerSettings]\r\nTamingSpeedMultiplier=3\r\nPlayerCharacterWaterDrainMultiplier=0.45\r\nDifficultyOffset=0.75\r\nOverrideOfficialDifficulty=5\r\n[Other]\r\nPlayerDamageMultiplier=81\r\n");
            File.WriteAllText(GameSettings.ServerFile(game.Game),"[/script/shootergame.shootergamemode]\nBabyCuddleIntervalMultiplier=0.1\nPerLevelStatsMultiplier_Player[7]=3.5\nbUseSingleplayerSettings=True\n; Keep this\n");
            var input=GameSettings.FromGame(game.Game,null);
            Assert(input.SinglePlayer==true&&input.Rates.Tame==3&&input.Tweaks?["BabyCuddleIntervalMultiplier"]==.1m,"server data");
            Assert(LocalProfile.Suggest(game.Game,input).Plan.Save=="TheIsland_01","new isolated default");
            Directory.CreateDirectory(Path.Combine(GameSettings.Saved(game.Game),"TheIsland_01"));
            Assert(LocalProfile.Suggest(game.Game,input).Plan.Save=="TheIsland_02","new world avoids existing");
            var script=Path.Combine(Path.GetDirectoryName(exe)!,"ark_server.bat");
            const string source="start ShooterGameServer.exe TheIsland?AltSaveDirectoryName=Team?Port=7779?QueryPort=27016?DifficultyOffset=0.9?OverrideOfficialDifficulty=6?ServerAdminPassword=ExampleAdmin?ServerPassword=ExamplePlayer?PlayerDamageMultiplier=2.5?AlwaysAllowStructurePickup=True -server -NoBattlEye";
            File.WriteAllText(script,source);
            Assert(LocalProfile.Suggest(game.Game,input).Source==null,"script without matching save skipped");
            var folderWorld=Directory.CreateDirectory(Path.Combine(GameSettings.Saved(game.Game),"Team")).FullName;
            var save=Path.Combine(folderWorld,"TheIsland.ark");File.WriteAllText(save,"world");
            var (plan,scriptName)=LocalProfile.Suggest(game.Game,input);
            Assert(scriptName=="ark_server.bat"&&plan.Save=="Team"&&plan.Info.QueryPort==27016&&plan.NoBE,"old world suggested");
            Assert(plan.HasSensitive&&plan.RequiresJoinSecret,"auth requirements preserved");
            var invite=PlayAddress.Invite(plan.Info with{Address="play.example.org",Name="Остров 雅",Mods=[10,42],Version="358.25",Build=19239750});
            Assert(!invite.Contains("ExampleAdmin")&&!invite.Contains("ExamplePlayer")&&!invite.Contains("Team")&&!invite.Contains("RCON"),"safe invite fields");
            var decoded=PlayAddress.Parse(invite);
            Assert(decoded.Host=="play.example.org"&&decoded.Game==7779&&decoded.Query==27016&&decoded.Full!.Name=="Остров 雅"&&decoded.Full.Mods.SequenceEqual(new ulong[]{10,42}),"unicode and both ports");
            Assert(PlayAddress.Invite(decoded.Full!)==invite,"canonical invite");
            Assert(PlayAddress.Invite(PlayAddress.Parse("Остров 雅",[decoded.Full!]).Full!)==invite,"favorite alias");
            Assert(PlayAddress.Parse("play.example.org:7779:27016").Short=="play.example.org:7779:27016","direct");
            Assert(PlayAddress.Parse("192.0.2.1:7779").Query==27016&&PlayAddress.Parse("192.0.2.1").Query==27015,"known ports");
            Assert(Listing.Steam(decoded.Host,decoded.Query)=="steam://connect/play.example.org:27016"&&Listing.ConsoleJoin(decoded.Host,decoded.Game)=="open play.example.org:7779","Steam vs console");
            foreach(string bad in new[]{"",":7777","127.1","0.0.0.0","a.exe -test","x:0:1","x:65535:1","x:1:2","x:2:2","steam://connect/evil:1","x:2:3:8",invite+"/a",invite.Replace("TheIsland","FakeWorld"),invite.Replace("358.25","fake"),invite.Replace("10,42","0"),new string('a',6200)})
                Rejected(()=>PlayAddress.Parse(bad),"bad invite");
            Rejected(()=>PlayAddress.Parse("Остров 雅",[decoded.Full!,decoded.Full!]),"non-unique name");
            Assert(!RadminStatus.Usable(IPAddress.Loopback)&&!RadminStatus.Usable(IPAddress.Any)&&!RadminStatus.Usable(IPAddress.Parse("169.254.2.3"))&&RadminStatus.Usable(IPAddress.Parse("192.0.2.17")),"adapter address choice");
            Assert(new RadminStatus(true,["192.0.2.17","192.0.2.18"]).Unique==null,"no blind address selection");
            Assert(RadminStatus.Download("ru")=="https://www.radmin-vpn.com/ru/"&&RadminStatus.Download("any")==RadminStatus.Home,"official links");
            Assert(WorldRates.Items.Length==42&&WorldRates.Optional.Count==36&&WorldRates.Items.Take(6).Select(q=>q.Key).SequenceEqual(Rates.Keys),"rate definitions");
            var draft=new RateDraft(plan);
            Assert(draft.Get(6)==.1m&&draft.Get(12)==2.5m&&draft.Get(15)==.45m&&draft.Get(28)==.9m&&draft.Get(29)==6&&draft.Get(32)==3.5m,"bat first and ini fallback");
            Assert(draft.Get(36)==.2m&&draft.Get(39)==.17m,"ARK tamed defaults");
            var kept=draft.Build();Assert(kept.Flags.Contains("OverrideOfficialDifficulty=6")&&!kept.Tweaks!.ContainsKey("PerLevelStatsMultiplier_DinoTamed[0]"),"unedited unknowns");
            draft.Preset(1);
            Assert(draft.Selected==1&&draft.Get(0)==2&&draft.Get(1)==3&&draft.Get(6)==.1m,"preset scope");
            draft.Set(0,4.5m);draft.Set(29,7);draft.Set(15,0);draft.Set(32,6.5m);draft.Set(36,.25m);draft.SinglePlayer=false;
            var edited=draft.Build();
            Assert(edited.Rates.Xp==4.5m&&draft.Selected==-1&&edited.Tweaks!["OverrideOfficialDifficulty"]==7&&edited.Flags.Contains("AlwaysAllowStructurePickup=True")&&!edited.Arguments()[0].Contains("OverrideOfficialDifficulty"),"avoid stale command override");
            Assert(WorldRates.Items[1].Read("1,3")==1.3m,"decimal comma");
            Rejected(()=>draft.Set(28,1.2m),"difficulty bound");
            Rejected(()=>draft.Set(28,-1m),"difficulty negative");
            Rejected(()=>draft.Set(0,0),"zero base rate");
            Rejected(()=>(plan with{Tweaks=new(){["ServerPassword"]=1}}).Checked(),"no unknown keys");
            Rejected(()=>(plan with{Tweaks=new(){["PlayerDamageMultiplier"]=100000}}).Checked(),"rate range");
            Rejected(()=>new IniDoc(GameSettings.ServerFile(game.Game)).Change(new(GameSettings.ModeSection,"bad[\n]","3")),"sanitized index");
            var stamp=LocalProfile.Stamp(game.Game,plan);
            Assert(stamp==LocalProfile.Stamp(game.Game,plan)&&stamp!=LocalProfile.Stamp(game.Game,edited),"start confirmation bound to plan");
            File.AppendAllText(exe,"v2");
            Assert(stamp!=LocalProfile.Stamp(game.Game,plan),"changing exe invalidates confirmation");
            GameSettings.WriteServer(game.Game,edited);
            var after=GameSettings.FromGame(game.Game,null);
            Assert(after.Rates.Xp==4.5m&&after.SinglePlayer==false&&after.Tweaks!["PlayerCharacterWaterDrainMultiplier"]==0&&after.Tweaks["OverrideOfficialDifficulty"]==7,"server settings round trip");
            var modeIni=File.ReadAllText(GameSettings.ServerFile(game.Game));
            Assert(modeIni.Contains("; Keep this")&&modeIni.Contains("PerLevelStatsMultiplier_Player[7]=6.5")&&modeIni.Contains("PerLevelStatsMultiplier_DinoTamed[0]=0.25"),"indexed settings + comments");
            Assert(File.ReadAllText(GameSettings.UserFile(game.Game,true)).Contains("[Other]\r\nPlayerDamageMultiplier=81")&&File.ReadAllText(save)=="world"&&File.ReadAllText(script)==source,"unrelated data untouched");
            Assert(Directory.GetFiles(GameSettings.Config(game.Game,true),"*.bak").Length==2,"INI backups");
            var old=JsonSerializer.Deserialize<WorkspaceOptions>("{\"Language\":\"uk\",\"Audio\":true}",LocalStore.Json)!;
            Assert(old.Language=="uk"&&old.Audio&&old.ApprovedStart==null,"v2 workspace reads");
            var file=Path.Combine(folder,"workspace.json");
            LocalStore.Save(file,new WorkspaceOptions(Last:edited,ApprovedStart:stamp));
            Assert(LocalStore.Read<WorkspaceOptions>(file).Last!.Checked().Tweaks!["PlayerDamageMultiplier"]==2.5m&&!File.ReadAllText(file).Contains("ExampleAdmin"),"v21 workspace");
            await CheckResume(game);
        }finally{EndFixture(root,folder);}
        Console.WriteLine($"PASS {checks} assertions for 2.1 invitations, rates, profiles, WOF resume and cancellation.");
    }
    static async Task CheckResume(Library lib)
    {
        string folder=Directory.CreateDirectory(Path.Combine(lib.Game,@"ShooterGame\Content\Assets")).FullName;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(lib.Game,Catalog.Exe))!);
        File.WriteAllText(Path.Combine(lib.Game,Catalog.Exe),"sample");
        File.WriteAllText(lib.Acf,"\"AppState\" { \"appid\" \"346110\" \"installdir\" \"ARK\" \"StateFlags\" \"4\" \"buildid\" \"12345\" \"SizeOnDisk\" \"50331648\" \"InstalledDepots\" { \"346111\" { \"manifest\" \"1\" } } }");
        var app=Installed.Read(lib)!;
        var data=new byte[1<<20];new Random(123).NextBytes(data.AsSpan(0,65536));
        for(int i=0;i<24;i++)File.WriteAllBytes(Path.Combine(folder,$"test-{i}.uasset"),data);
        var expected=SHA256.HashData(data);
        using var probe=new Job(_=>{});
        var initial=Maintenance.Analyze(app,probe);
        Assert(initial.Files.Count==24&&initial.PackedBytes==0,"initial no WOF");
        var limits=new Safety(16L<<20,1);
        // Simulate a stop after four finished assets and reopen the launcher from disk.
        await Maintenance.ChangeAsync(initial with{Files=initial.Files.Take(4).ToList()},PackMode.Fast,false,probe,limits);
        var resumed=Maintenance.Analyze(app,probe);
        Assert(resumed.Owned==4&&resumed.PackedBytes==(4L<<20)&&resumed.ToPack==(20L<<20),"fresh analysis finds earlier files");
        using(var c=new Job(_=>{})){
            c.Pause(true);
            var paused=Maintenance.ChangeAsync(resumed,PackMode.Max,false,c,limits);
            await Task.Delay(75);
            Assert(!paused.IsCompleted,"paused workers really wait");
            c.Cancel();
            bool stopped=false;
            try{await paused;}catch(OperationCanceledException){stopped=true;}
            Assert(stopped&&!c.IsPaused&&Maintenance.Analyze(app,probe).Owned==4,"stop during pause adds no work");
        }
        var events=new List<Meter>();
        using var job=new Job(m=>events.Add(m));
        var done=await Maintenance.ChangeAsync(resumed,PackMode.Max,false,job,limits);
        Assert(events[0].Done==4L<<20&&events[0].Total==24L<<20&&events[0].Prior==4L<<20&&Math.Abs(events[0].Ratio-1d/6)<1e-7,"first progress is 16.7 percent");
        Assert(events[^1].Ratio==1&&events[^1].Files==24&&done.Changed==20,"100 percent without redoing files");
        var final=Maintenance.Analyze(app,probe);
        Assert(final.Owned==24&&final.ToPack==0&&final.Files.Count(i=>i.Packed==PackMode.Fast)==4,"4 original XPRESS + 20 new LZX");
        Assert(File.ReadAllLines(lib.Journal).Count(l=>l.Contains('\t'))==24,"no duplicate writes");
        var noOp=await Maintenance.ChangeAsync(final,PackMode.Max,false,probe,limits);
        Assert(noOp.Changed==0,"finished stay done");
        var restored=await Maintenance.ChangeAsync(final,PackMode.Max,true,probe,limits);
        Assert(restored.Changed==24&&Directory.GetFiles(folder).All(p=>SHA256.HashData(File.ReadAllBytes(p)).SequenceEqual(expected)),"integrity after decompression");
        var readyAgain=Maintenance.Analyze(app,probe);
        Assert(readyAgain.Remaining(PackMode.Max)==24L<<20&&readyAgain.NoSavings.Count==0,"manual restore may be compressed again");
        // Throttle only the first report in this test so a real stop occurs between
        // completed WOF transforms even on the fastest SSD.
        Job? stopAfterOne=null;
        using(stopAfterOne=new Job(m=>{
            if(m.Files==0)Thread.Sleep(215);
            else stopAfterOne!.Cancel();
        })){
            bool cancelled=false;
            try{await Maintenance.ChangeAsync(readyAgain,PackMode.Fast,false,stopAfterOne,limits);}
            catch(OperationCanceledException){cancelled=true;}
            Assert(cancelled,"cancel a live compression task");
        }
        var afterStop=Maintenance.Analyze(app,probe);
        Assert(afterStop.Owned==1&&afterStop.PackedBytes==1L<<20,"stop after one file before next worker");
        events.Clear();
        var rest=await Maintenance.ChangeAsync(afterStop,PackMode.Fast,false,job,limits);
        Assert(rest.Changed==23&&events[0].Done==1L<<20&&events[0].Total==24L<<20,"a newly started pass inherits real progress");
        var back=await Maintenance.ChangeAsync(Maintenance.Analyze(app,probe),PackMode.Fast,true,probe,limits);
        Assert(back.Changed==24,"all files still recoverable after stop and resume");
        var bytes=new byte[262144];new Random(905).NextBytes(bytes);
        var raw=Path.Combine(folder,"random.uasset");File.WriteAllBytes(raw,bytes);
        var one=Maintenance.Analyze(app,probe);
        var file=one.Files.Single(f=>f.Relative.EndsWith("random.uasset"));
        var tryOnce=await Maintenance.ChangeAsync(one with{Files=[file]},PackMode.Fast,false,probe,limits);
        var checkedOnce=Maintenance.Analyze(app,probe);
        Assert(tryOnce.Changed==0&&checkedOnce.NoSavings.ContainsKey(file.Relative)&&!Journal.Read(lib).ContainsKey(file.Relative),"non-saving resource recorded without ownership");
        Assert(checkedOnce.Handled(file,PackMode.Fast)&&!checkedOnce.Handled(file,PackMode.Max),"only skip matching algorithm");
        Assert(checkedOnce.Remaining(PackMode.Fast)==24L<<20&&checkedOnce.Processed(PackMode.Fast)==bytes.Length,"account for verified no-savings work");
        long size=new FileInfo(lib.Journal).Length;
        var noRepeat=await Maintenance.ChangeAsync(checkedOnce with{Files=[file]},PackMode.Fast,false,probe,limits);
        Assert(noRepeat.Changed==0&&new FileInfo(lib.Journal).Length==size&&File.ReadAllBytes(raw).SequenceEqual(bytes),"skip unnecessary repeat compression");
        File.SetLastWriteTimeUtc(raw,File.GetLastWriteTimeUtc(raw).AddMinutes(-5));
        Assert(!Maintenance.Analyze(app,probe).Handled(file,PackMode.Fast),"changed file invalidates no-savings marker");
    }
}
