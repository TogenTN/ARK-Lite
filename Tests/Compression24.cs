using ArkLite;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

internal static partial class Program
{
    static async Task Compression24(string fixture)
    {
        Assert(SpaceGoal.Parse("")==null&&SpaceGoal.Parse("1,25")==1250000000&&SpaceGoal.Parse("1.25")==1250000000,"locale and decimal GB");
        foreach(string s in new[]{"0","-1","NaN","100001","1e8","0.0001","1,2.5"})Assert(SpaceGoal.Parse(s)==-1,"reject "+s);
        Assert(!new SpaceGoal(2,0,PackMode.Max,2).Valid&&!new SpaceGoal(0,0,PackMode.Fast,0).Valid,"goal invariants");
        var lib=new Library(fixture);
        string dir=Directory.CreateDirectory(Path.Combine(lib.Game,@"ShooterGame\Content\Maps\TheIsland")).FullName;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(lib.Game,Catalog.Exe))!);
        File.WriteAllText(Path.Combine(lib.Game,Catalog.Exe),"synthetic");
        var data=new byte[4<<20];
        for(int i=0;i<data.Length;i+=4096)data[i]=(byte)(i/4096%79);
        var expected=SHA256.HashData(data);
        string[] files=Enumerable.Range(1,7).Select(i=>Path.Combine(dir,"goal-"+i+".uasset")).ToArray();
        foreach(string f in files)File.WriteAllBytes(f,data);
        long total=(long)data.Length*files.Length;
        File.WriteAllText(lib.Acf,"\"AppState\" { \"appid\" \"346110\" \"installdir\" \"ARK\" \"StateFlags\" \"4\" \"buildid\" \"54321\" \"SizeOnDisk\" \""+total+"\" \"InstalledDepots\" { \"346111\" { \"manifest\" \"1\" } } }");
        var game=Installed.Read(lib)!;
        using var job=new Job(_=>{});
        var normal=Safety.Standard;
        var scan=Maintenance.Analyze(game,job);
        Assert(scan.Files.Count==files.Length&&scan.Owned==0,"new fixture");
        var past=new PackReading(lib.Short,PackMode.Fast,0,false,32L<<20,12L<<20,40,9);
        var forecast=Forecast.Estimate(scan,PackMode.Fast,false,past,64L<<20,18,null,DriveClass.Solid);
        Assert(forecast.Observed&&forecast.Saved==24L<<20&&forecast.Seconds==80,"measured projection");
        Assert(Forecast.Estimate(scan,PackMode.Fast,false,past,64L<<20,18,6L<<20,DriveClass.Solid).Seconds==20,"target-limited time");
        Assert(!past.Fits(scan.LargeOnly(),PackMode.Fast,false)&&!past.Fits(scan,PackMode.Max,false)&&!past.Fits(scan,PackMode.Fast,true),"different modes isolated");
        Assert(!(past with{Drive="?"}).Fits(scan,PackMode.Fast,false)&&!(past with{Seconds=double.NaN}).Fits(scan,PackMode.Fast,false),"unusable history");
        Assert(!Forecast.Estimate(scan,PackMode.Fast,true,past,64L<<20,18,null,DriveClass.Rotating).Observed,"fallback on new settings");
        var earlier=await Maintenance.ChangeAsync(scan,PackMode.Fast,false,job,normal,new(1000000,0,PackMode.Fast,0));
        Assert(earlier.Changed==1&&earlier.AttemptedCount==1&&earlier.Saved>=1000000,"first job stops after reaching target");
        scan=Maintenance.Analyze(game,job).LargeOnly(2);
        var goal=new SpaceGoal(6100000,scan.Saved,PackMode.Fast,2);
        Assert(goal.Credit(scan)==0&&scan.Saved==earlier.Saved,"earlier unrelated savings excluded");
        var replay=JsonSerializer.Deserialize<SpaceGoal>(JsonSerializer.Serialize(goal));
        Assert(replay==goal,"saved goal");
        // Simulate a stop after one committed file and a completely fresh launcher scan.
        var partial=await Maintenance.ChangeAsync(scan with{Files=[scan.Files.First(x=>x.Packed==null)]},PackMode.Fast,false,job,normal,goal);
        Assert(partial.Saved is >0 and <6100000&&partial.TargetBytes==goal.Requested&&partial.Credited==0,"shortfall reported");
        var resumed=Maintenance.Analyze(game,job,true).LargeOnly(2);
        Assert(goal.Credit(resumed)==partial.Saved,"resume uses physical savings");
        Meter? last=null;
        using var progress=new Job(m=>last=m);
        var result=await Maintenance.ChangeAsync(resumed,PackMode.Fast,false,progress,normal,replay);
        Assert(result.Credited==partial.Saved&&result.Saved+result.Credited>=goal.Requested&&result.Changed==1,"exact resume and stop");
        Assert(last is {Ratio:1}&&last.Prior==partial.Saved&&last.Total==goal.Requested,"goal progress");
        var fresh=Maintenance.Analyze(game,job);
        var nothing=await Maintenance.ChangeAsync(fresh.LargeOnly(2),PackMode.Fast,false,job,normal,replay);
        Assert(nothing.Changed==0&&nothing.AttemptedBytes==0&&fresh.Owned==3,"repeating complete goal is a no-op");
        try{await Maintenance.ChangeAsync(fresh,PackMode.Fast,false,job,normal,replay);throw new Exception("accepted wrong cutoff");}catch(ArgumentException){Assert(true,"reject goal on different pass");}
        var space=SpaceReport.Read(lib.Game,job);
        Assert(space.Groups.Sum(r=>r.Bytes)==space.OnDisk&&space.Groups.Sum(r=>r.Files)==space.Files&&space.Saved==fresh.Saved,"disk totals");
        Assert(space.Groups.Single(x=>x.Category==Area.Maps) is {Name:"The Island",Files:7},"per map");
        Assert(DiskBreakdown.Locate(@"ShooterGame\Content\Mods\731604991\x.umap").Item1==Area.Mods,"numeric mod");
        Assert(DiskBreakdown.Locate(@"ShooterGame\Content\Mods\Ragnarok\o.uasset")== (Area.Maps,"Ragnarok"),"official map under mods");
        Assert(DiskBreakdown.Locate(@"ShooterGame\Saved\ServerWorld_01\world.ark").Item1==Area.Saves,"world folder");
        Assert(DiskBreakdown.Locate(@"ShooterGame\Saved\Logs\ark.log").Item1==Area.Base,"logs are not saves");
        await Maintenance.ChangeAsync(fresh,PackMode.Fast,true,job,normal);
        foreach(string f in files)Assert(SHA256.HashData(File.ReadAllBytes(f)).SequenceEqual(expected),"restore goal files");
        Assert(SpaceReport.Read(lib.Game,job).Saved==0,"full reversal");

        var settings=GameSettings.UserFile(lib.Game,false);
        Directory.CreateDirectory(Path.GetDirectoryName(settings)!);
        File.WriteAllText(settings,"[Other]\r\nUnrelated=keep\r\n[ScalabilityGroups]\r\nsg.ShadowQuality=3\r\n");
        var fingerprint=VideoPreset.Fingerprint(lib.Game);
        Assert(VideoPreset.Active(lib.Game)==-1,"custom video settings");
        VideoPreset.Set(lib.Game,VideoPreset.All[0]);
        Assert(VideoPreset.Active(lib.Game)==0&&VideoPreset.Fingerprint(lib.Game)!=fingerprint,"apply FPS profile");
        VideoPreset.Set(lib.Game,null);
        Assert(VideoPreset.Fingerprint(lib.Game)==fingerprint&&File.ReadAllText(settings).Contains("Unrelated=keep"),"undo video profile");
    }
}
