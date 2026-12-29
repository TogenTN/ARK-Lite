using System.IO;
using ArkLite;

internal static partial class Program
{
    static async Task Improvements(string root)
    {
        var quiet=Safety.For(true);var norm=Safety.For(false);
        Assert(norm.Parallelism==3&&norm.DownloadWorkers==6&&norm.FileWorkers==6,"normal worker counts");
        Assert(quiet.Parallelism==1&&quiet.DownloadWorkers==2&&quiet.FileWorkers==1,"quiet worker limits");
        Assert(norm.Reserve==quiet.Reserve&&quiet.Reserve==Storage.Reserve,"reserve invariant");
        var r=new RateWindow();
        Meter next=new("files","n",0,100L<<20,Network:0);
        Assert(r.Observe(next,10).Speed==null,"needs sample window");
        Assert(r.Observe(next with { Done=8388608,Network=1048576 },500).SecondsLeft==null,"no ETA too soon");
        var reading=r.Observe(next with {Done=20L<<20,Network=4L<<20},2010);
        Assert(reading.Speed==2097152&&reading.SecondsLeft==8,"distinguish wire bytes and logical work");
        Assert(reading.SpeedLabel=="2 МиБ/с"&&reading.Remaining=="≈ 8 с","display rate");
        Assert(r.Observe(next with {Done=10,Network=1},2510).Speed==null,"regression resets timeline");
        Assert(r.Observe(next with {Done=15,Network=2,Total=500},5510).SecondsLeft==null,"new size resets timeline");
        var phase=next with {Title="verify",Total=500,Done=0,Unit=ProgressUnit.Files,Network=null};
        Assert(r.Observe(phase,6010).SecondsLeft==null,"phase starts with clean counters");
        Assert(r.Observe(phase with {Done=60},8010).Speed==30,"by file rather than byte");
        for(int i=1;i<=7;i++)reading=r.Observe(phase with {Done=60},8010+4000*i);
        Assert(reading.SecondsLeft==null&&reading.SpeedLabel=="—","no false countdown on stalled transfer");
        Assert(r.Observe(next with {Unit=ProgressUnit.Scan},42010).Speed==null,"skip metadata speed");
        var scan=new Meter("inventory","",0,0,Files:100,Unit:ProgressUnit.Scan);
        r.Observe(scan,44000);
        var scanned=r.Observe(scan with{Files=2100,Done=400L<<30},46000);
        Assert(scanned.Speed==1000&&scanned.Elapsed==46&&scanned.SecondsLeft==null,"scan measures files without invented ETA");
        Assert(r.Observe(scan,50000).Speed==null,"reset metadata counts on a new pass");
        Assert((next with{SecondsLeft=3900}).Remaining=="≈ 1 ч 5 мин","hours and minutes");
        using(var running=new Job(_=>{})){
            running.Pause(true);running.Pause(true);
            using var local=new CancellationTokenSource();
            var waiting=running.WaitAsync(local.Token);
            Assert(!waiting.IsCompleted&&running.IsPaused,"paused worker");
            local.Cancel();
            try{await waiting.WaitAsync(TimeSpan.FromSeconds(1));}catch(OperationCanceledException){}
            Assert(waiting.IsCanceled&&!running.Token.IsCancellationRequested,"parallel failure breaks pause");
            var nextWorker=running.WaitAsync();running.Pause(false);
            await nextWorker.WaitAsync(TimeSpan.FromSeconds(1));
            Assert(!running.IsPaused,"resumed worker");
            running.Pause(true);var exit=running.WaitAsync();running.Cancel();
            try{await exit.WaitAsync(TimeSpan.FromSeconds(1));}catch(OperationCanceledException){}
            Assert(exit.IsCompleted&&running.Token.IsCancellationRequested,"cancel while paused");
        }
        var scratch=Path.Combine(root,"acf-"+Guid.NewGuid().ToString("N"));
        var library=new Library(scratch);Directory.CreateDirectory(library.Apps);
        try{
            File.WriteAllText(library.Acf,"\"AppState\" { \"appid\" \"346110\" \"installdir\" \"ARK\" \"StateFlags\" \"1026\" \"BytesDownloaded\" \"15440008888\" \"BytesToDownload\" \"35200000000\" \"BytesToStage\" \"137000000000\" \"BytesStaged\" \"1120000000\" }");
            var state=Installed.Read(library)!;
            Meter transfer=Launcher.SteamMeter(state,"pending");
            Assert(transfer.Network==15440008888L&&transfer.Total==35200000000L,"64-bit network counter from Steam");
            var disk=Launcher.SteamMeter(state with{Received=state.Expected},"pending");
            Assert(disk.Network==null&&disk.Done==1120000000&&disk.Total==137000000000L,"stage counter after download");
            var unknown=Launcher.SteamMeter(state with{Expected=0,ToStage=0},"pending");
            Assert(unknown.Total==0&&unknown.Detail=="pending","unknown Steam progress remains unknown");
            Assert(Launcher.SteamMeter(null,"no app").Detail=="no app","no app");
        }finally{
            if(File.Exists(library.Acf))File.Delete(library.Acf);
            Directory.Delete(library.Apps);Directory.Delete(scratch);
        }
        foreach(var folder in new[]{"Saved","SaveGames","Config","Binaries","BattlEye","Mods\\12345","Workshop","Cache","Crashes","Logs","Plugins","Mods\\Ragnarok\\Saved"})
            Assert(!PathRules.Eligible(@"ShooterGame\Content\"+folder+@"\a.uasset",80000),"excluded "+folder);
        Assert(PathRules.Eligible("ShooterGame/Content/Mods/Ragnarok/data.uasset",65536),"official map allowed");
        Assert(!PathRules.Eligible("ShooterGame/Content/Mods/Ragnarok/../../a.uasset",65536),"traversal");
        Assert(!PathRules.Eligible("ShooterGame/Content/stream:extra.uasset",65536),"alternate stream");
        Assert(!PathRules.Eligible("ShooterGame/Content/t.uasset",800),"size threshold");
        Assert(!PathRules.Eligible("ShooterGame/Content/t.uasset",4L<<30),"large files threshold");
        Console.WriteLine("PASS "+checks+" 1.1 progress, pause, workers, paths and Steam metadata assertions.");
    }
}
