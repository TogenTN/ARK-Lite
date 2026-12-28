using System.IO;
using ArkLite;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
internal static partial class Program
{
    static void ReadOnlyData(string steam)
    {
        var pc=Machine.Read();
        using(var meter=new LiveMeter()){
            meter.Read();Thread.Sleep(1150);var sample=meter.Read();
            Console.WriteLine($"Telemetry: RAM {pc.Ram} GPU {pc.Gpu.Name} VRAM {pc.Gpu.Bytes} threads {pc.Threads} CPU% {sample.Cpu:0.0} GPU% {sample.Gpu:0.0}");
        }
        var libs=SteamFiles.Libraries(steam);
        var app=libs.Select(Installed.Read).First(a=>a?.Complete==true)!;
        var root=app.Lib.Game;
        var basic=GameSettings.FromGame(root,app);
        int understood=0,total=0;
        foreach(var bat in new DirectoryInfo(Path.GetDirectoryName(GameSettings.Exe(root))!).EnumerateFiles("ARK*.bat").OrderByDescending(x=>x.LastWriteTimeUtc)){
            total++;try{
                var plan=BatReader.Read(bat.FullName,basic);
                if(total==1){
                    Console.WriteLine("Latest: "+plan.Info.Map+" "+plan.Info.GamePort+" "+plan.Info.QueryPort+" "+plan.Save+" "+plan.NoBE);
                }
                understood++;
            }catch(InvalidDataException){}
        }
        Console.WriteLine($"Read-only: {understood}/{total} BAT, {Recovery.Find(root).Length} save folders, {OtherGames.Find(libs).Count} other apps, {Cleanup.Find(root).Length} old logs");
        foreach(var depot in LocalManifests(steam)){
            long[] vals=new long[4];
            foreach(var f in depot.Manifest.Files!){
                long sz=(long)f.TotalSize;
                if(PathRules.Eligible(f.FileName,sz))vals[(int)SmartPack.For(PackMode.Smart,f.FileName,sz)]+=sz;
            }
            double totalBytes=vals.Sum();
            Console.WriteLine(FormattableString.Invariant($"smart {depot.Source.Pack.Depot} {vals[0]/totalBytes:F6} {vals[2]/totalBytes:F6} {vals[1]/totalBytes:F6}"));
        }
    }
    static void Rejected(Action run,string name)
    {
        try{run();}catch(Exception e)when(e is InvalidDataException or IOException or InvalidOperationException or ArgumentException){Assert(true,name);return;}
        throw new Exception("Unexpected acceptance: "+name);
    }
    static string Fixture(string root)
    {
        string path=Path.Combine(root,"ase-two-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);return path;
    }
    static void EndFixture(string root,string folder)
    {
        if(!Path.GetFullPath(folder).StartsWith(Path.GetFullPath(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||
           !Path.GetFileName(folder).StartsWith("ase-two-")||!Guid.TryParseExact(Path.GetFileName(folder)[8..],"N",out _))throw new InvalidDataException();
        PathRules.CheckNoLinks(folder);
        foreach(string p in Directory.EnumerateFileSystemEntries(folder,"*",SearchOption.AllDirectories))
            if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new IOException("unexpected link");
        Directory.Delete(folder,true);
    }
    static void Suite2(string root)
    {
        string folder=Fixture(root);
        var game=new Library(folder);
        Directory.CreateDirectory(game.Apps);
        Directory.CreateDirectory(GameSettings.Config(game.Game,true));
        string cfg=GameSettings.UserFile(game.Game,true);
        File.WriteAllText(cfg,"[ServerSettings]\r\nXPMultiplier=2.5\r\nPrivateThing=KeepThis\r\nActiveMods=99,100\r\n\r\n[Other]\r\nXPMultiplier=99\r\n",new UTF8Encoding(true));
        var doc=GameSettings.FromGame(game.Game,null);
        const string example="rem ShooterGameServer.exe Extinction?Port=7800\nset PORT=7779\r\nstart \"\" \"ShooterGameServer.exe\" \"TheIsland?SessionName=Session?Port=%PORT%?QueryPort=27016?AltSaveDirectoryName=TheIsland_NEW_01?ServerAdminPassword=NeverExport?AlwaysAllowStructurePickup=True?GameModIds=300,400,200\" -log -NoBattlEye";
        var plan=BatReader.Parse(example,doc);
        Assert(plan.Info.Map=="TheIsland"&&plan.NoBE&&plan.Info.GamePort==7779&&plan.Info.QueryPort==27016&&plan.Save=="TheIsland_NEW_01","BAT parse");
        Assert(plan.Info.Mods.SequenceEqual(new ulong[]{300,400,200})&&plan.Flags.Single()=="AlwaysAllowStructurePickup=True","mods/flags");
        Assert(plan.HasSensitive&&!JsonSerializer.Serialize(plan).Contains("NeverExport"),"no credentials persisted");
        Assert(plan.Rates.Xp==2.5m,"ini defaults");
        var p=(plan.Info with{Address="play.example.org",Version="358.25",Branch="preaquatica"}).Checked();
        string export=Path.Combine(folder,"world.arklite");p.Export(export);
        var loaded=Together.Import(export);
        Assert(loaded.Mods.SequenceEqual(p.Mods)&&loaded.Address==p.Address&&!File.ReadAllText(export).Contains("Password"),"share round trip");
        var inst=new Installed(game,"preaquatica",555,4,10000,new(){{Catalog.Base,4}},"358.25");
        Assert(MatchReport.Compare(p,inst,p.Mods,p.Mods,true).Ready,"ready");
        Assert(!MatchReport.Compare(p,inst,p.Mods,p.Mods.Reverse(),true).Ready,"check order");
        Assert(!MatchReport.Compare(p with{Build=556},inst,p.Mods,null,true).VersionOk,"build mismatch");
        Assert(!MatchReport.Compare(p with{Map="Ragnarok"},inst,[],null,true).MapOk,"missing map");
        Assert(MatchReport.Compare(p,inst,[],null,true).Missing.Length==3,"missing mods");
        foreach(string bad in new[]{"","http://bad.host","127.1","a?password=x","user:password@host","192.168.0.5:7777","file:///tmp","-command","224.0.0.1","x\nrun","a/b"})
            Rejected(()=>(p with{Address=bad}).Checked(),"address");
        Rejected(()=>(p with{Map="Aquatica"}).Checked(),"branch");
        Rejected(()=>(p with{Mods=[1,1]}).Checked(),"duplicates");
        Rejected(()=>BatReader.Parse("echo ShooterGameServer.exe Ragnarok?Port=123",doc),"ignore echo");
        Rejected(()=>BatReader.Parse(example+"\n"+example,doc),"ambiguous");
        Rejected(()=>(plan with {Save="..\\SavedArks"}).Checked(),"no traversal");
        foreach(var protectedFolder in new[]{"LocalProfiles","SavedArksLocal","FjordurSavedArksLocal","Config","Clusters","Logs","_arklite-before-internal"})
            Rejected(()=>(plan with{Save=protectedFolder}).Checked(),"protected world folder");
        Rejected(()=>(plan with{ConsolePort=plan.Info.GamePort+1}).Checked(),"reserved port");
        Rejected(()=>(plan with {Flags=["RunSomething=1"]}).Checked(),"whitelist");
        File.WriteAllText(export,File.ReadAllText(export).TrimEnd().TrimEnd('}')+",\"Exec\":\"bad\"}");
        Rejected(()=>Together.Import(export),"unknown data");
        GameSettings.WriteServer(game.Game,plan with{Rates=new(3,4,5,6,7,0.75m)});
        var checkIni=new IniDoc(cfg);
        Assert(checkIni.Get("ServerSettings","XPMultiplier")=="3"&&checkIni.Get("Other","XPMultiplier")=="99","write scoped");
        Assert(checkIni.Get("ServerSettings","PrivateThing")=="KeepThis"&&File.ReadAllBytes(cfg).AsSpan().StartsWith(Encoding.UTF8.Preamble),"preserve BOM and settings");
        Assert(GameSettings.FromGame(game.Game,null).Rates.Mating==.75m,"breeding ini");
        Assert(Directory.GetFiles(Path.GetDirectoryName(cfg)!,"*.bak").Length==1,"settings backup");
        File.AppendAllText(cfg,";edit");Rejected(checkIni.Check,"concurrent edit");
        File.AppendAllText(cfg,"\r\n[ServerSettings]\r\nActiveMods=0\r\nXPMultiplier=not-a-number\r\n");
        var uncertain=GameSettings.FromGame(game.Game,null);
        Assert(uncertain.RatesUnconfirmed&&uncertain.Info.Mods.Length==0&&uncertain.Rates.Harvest==5,"invalid rates flag, retain others");
        Rejected(()=>GameSettings.WriteServer(game.Game,uncertain),"cannot blindly replace rates");
        var save=Path.Combine(GameSettings.Saved(game.Game),plan.Save);Directory.CreateDirectory(save);
        string world=Path.Combine(save,"TheIsland.ark");
        File.WriteAllText(world,"dinos");File.WriteAllText(Path.Combine(save,"1.arkprofile"),"survivor");File.WriteAllText(Path.Combine(save,"2.arktribe"),"tribe");File.WriteAllText(Path.Combine(save,"unused.ini"),"NeverExport");
        File.WriteAllText(Path.Combine(save,"private.ini.bak"),"do not include");
        Rejected(()=>Recovery.CheckServerWorld(game.Game,plan with{Info=plan.Info with{Map="Ragnarok"}}),"wrong world");
        Recovery.CheckServerWorld(game.Game,plan);
        using var job=new Job(_=>{});
        var backup=Recovery.Create(game.Game,plan.Save,Recovery.Store(folder),job,1);
        Assert(backup.Count==3&&Recovery.Archives(Recovery.Store(folder)).Length==1,"snapshot list");
        Rejected(()=>Recovery.Create(game.Game,"Config",Recovery.Store(folder),job,1),"exclude config");
        using(var cancel=new Job(_=>{})){
            cancel.Cancel();
            try{Recovery.Create(game.Game,plan.Save,Recovery.Store(folder),cancel,1);throw new Exception("cancel failed");}catch(OperationCanceledException){}
            Assert(!Directory.EnumerateFiles(Recovery.Store(folder),"*.partial").Any(),"no partial backup");
        }
        string tamper=Path.Combine(Recovery.Store(folder),"world-bad.zip");
        File.Copy(backup.Path,tamper);
        using(var zip=System.IO.Compression.ZipFile.Open(tamper,System.IO.Compression.ZipArchiveMode.Update)){
            var e=zip.GetEntry("saved/TheIsland.ark")!;
            e.Delete();using var writer=zip.CreateEntry("saved/TheIsland.ark").Open();writer.Write("xxxxx"u8);
        }
        Rejected(()=>Recovery.Restore(game.Game,Recovery.Store(folder),backup with{Path=tamper},job,1),"corrupt backup");
        Assert(File.ReadAllText(world)=="dinos"&&!Directory.EnumerateDirectories(GameSettings.Saved(game.Game),"_arklite-load-*").Any(),"no leftovers after blocked restore");
        File.WriteAllText(world,"other dinos");
        var former=Recovery.Restore(game.Game,Recovery.Store(folder),backup,job,1);
        Assert(File.ReadAllText(world)=="dinos"&&File.ReadAllText(Path.Combine(former,"TheIsland.ark"))=="other dinos","restore and retain");
        Assert(!File.Exists(Path.Combine(save,"unused.ini"))&&File.Exists(Path.Combine(former,"unused.ini")),"do not archive ini");
        var logs=Path.Combine(GameSettings.Saved(game.Game),"Logs");Directory.CreateDirectory(logs);
        foreach(var f in new[]{"only.log","saved.ark","new.log"}){
            string file=Path.Combine(logs,f);File.WriteAllText(file,"test");if(f!="new.log")File.SetLastWriteTimeUtc(file,DateTime.UtcNow.AddDays(-20));
        }
        Assert(Cleanup.Find(game.Game).Single().Path.EndsWith("only.log"),"only old logs listed");
        foreach(string bad in new[]{@"save\file.pak",@"Saved\foo\demo.pak",@"easyAnticheat\pack.pak",@"foo\bin\game.assets",@"Mods\pack.vpk",@"Mods\test.umap","test.exe","../file.pak","profile.sav","stuff.ini"})Assert(!OtherGames.Eligible(bad,262144),"other game scope");
        Assert(OtherGames.Eligible(@"assets\file.pak",524288),"data package");
        Assert(SmartPack.For(PackMode.Smart,"test.uasset",90000)==PackMode.Fast,"fast");
        Assert(SmartPack.For(PackMode.Smart,"test.umap",40000000)==PackMode.Balanced,"balanced");
        Assert(SmartPack.For(PackMode.Smart,"test.uasset",40000000)==PackMode.Max,"max");
        var gfx=GameSettings.UserFile(game.Game,false);
        Directory.CreateDirectory(Path.GetDirectoryName(gfx)!);
        File.WriteAllText(gfx,"[ScalabilityGroups]\r\nsg.ResolutionQuality=87\r\nsg.TextureQuality=3\r\n[User]\r\nFov=92\r\n");
        VideoPreset.Set(game.Game,VideoPreset.All[0]);
        Assert(new IniDoc(gfx).Get("ScalabilityGroups","sg.ResolutionQuality")=="75","profile applied");
        File.AppendAllText(gfx,"UserEdit=42\r\n");
        VideoPreset.Set(game.Game,null);
        var orig=new IniDoc(gfx);
        Assert(orig.Get("User","UserEdit")=="42"&&orig.Get("ScalabilityGroups","sg.ResolutionQuality")=="87"&&orig.Get("ScalabilityGroups","sg.IBLQuality")==null,"rollback graphics only");
        EndFixture(root,folder);Console.WriteLine("PASS "+checks+" profile, import, rates, backups, cleanup and smart policy checks.");
    }
}
