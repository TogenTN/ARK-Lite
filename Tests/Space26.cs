using ArkLite;
using System.IO;
using System.Security.Cryptography;
using SteamKit2;

internal static partial class Program
{
    static async Task CheckSpace26(string root)
    {
        const long gb=1_000_000_000;
        var pick=new Selection(Branch.PreAquatica,PackMode.Balanced,[Catalog.Base]);
        var steam=InstallRoom.For(pick,false,96*gb);
        var stream=InstallRoom.For(pick,true,96*gb);
        Assert(steam.Gap>0&&stream.Gap==0&&steam.After==stream.After,"distinguish initial and final size");
        Assert(stream.Recommended>stream.After+Storage.Reserve&&steam.Recommended>pick.Raw,"include a planning margin");
        Assert(InstallRoom.For(pick,true,1,true).Gap==0,"resume never quotes a full reinstall deficit");
        var asa=AsaCatalog.Pick([AsaInstall.Base]);
        Assert(InstallRoom.For(asa,true,1).After==asa.Raw,"never assume Evolved compression on Ascended");
        Assert(asa.Download==211708371840&&asa.Raw==230173663512,"base transfer and logical bytes differ");
        Assert(AsaCatalog.Pick(AsaCatalog.Packs.Where(p=>p.Depot!=2849450).Select(p=>p.Depot)).Download==343490808704,
            "network totals match the sampled Steam manifest");
        foreach(string value in new[]{"0.001","0,001"," 0.001 "})
            Assert(DiskRoom.TryAmount(value,out long n)&&n==1_000_000,"fractional GB");
        foreach(string value in new[]{"","0","-1","1,2.3","1.","6e3","0.0001","100000","0x20","9999999999999999999999999"})
            Assert(!DiskRoom.TryAmount(value,out _),"invalid Steam amount "+value);
        Assert(DiskRoom.Shortfall(80*gb,30*gb,false,30*gb)==50*gb,"Steam asks for total space");
        Assert(DiskRoom.Shortfall(80*gb,30*gb,true,30*gb)==80*gb,"Steam gives shortfall directly");
        Assert(DiskRoom.Shortfall(80*gb,40*gb,true,30*gb)==70*gb,"refresh credits newly freed bytes");
        Assert(DiskRoom.Shortfall(80*gb,90*gb,false,30*gb)==0,"negative shortfall clamped");
        Assert(DiskRoom.Missing(1)==Catalog.SimpleSize(1_000_000)&&!DiskRoom.Missing(gb+1).Equals(Catalog.SimpleSize(gb)),"round shortfalls up");
        Assert(SpaceGoal.Parse(DiskRoom.Goal(1))==1_000_000&&SpaceGoal.Parse(DiskRoom.Goal(2*gb+1))==2*gb+1_000_000,"round goals up to supported precision");

        var file=new Payload(Catalog.Base,@"ShooterGame\Content\a.uasset",32L<<20,[],[]);
        var tail=Enumerable.Repeat(file,18).ToArray();
        Assert(Transfer.Peak(file,false)==72L<<20&&Transfer.Peak(file,false,10L<<20)==62L<<20,"current file and pack buffer");
        Assert(Transfer.Batch(tail,0,false,90L<<20,6)==1&&Transfer.Batch(tail,0,false,144L<<20,6)==2,"reduce parallel work near reserve");
        Assert(Transfer.Batch(tail,0,false,8*gb,6)==18&&Transfer.Batch(tail,0,false,8*gb,1)==1,"respect quiet setting");
        var sizes=new[]{60,1,2,40,16}.Select(n=>new Candidate(n.ToString(),(long)n<<20,0,null,null)).ToArray();
        var order=PackPlan.OnTightDisk(sizes,24L<<20);
        Assert(order.Select(x=>x.Relative).SequenceEqual(["16","2","1","40","60"]),"prioritize what fits above the reserve");
        Assert(PackPlan.OnTightDisk(sizes,0).First().Length==1<<20,"report smallest possible requirement if nothing fits");
        var big=file with{Name=@"ShooterGame\Content\Paks\pakchunk0-Windows.ucas",Length=205*gb};
        Assert(Transfer.Peak(big,true)==132L<<20,"do not require the size of a large sparse package up front");
        var game=new AsaInstall(new Library(root),1,4,100*gb,1*gb,95*gb,95*gb,[],1,true);
        AsaPart Map(uint id,long size)=>new(new(id,123,size,id),size,1);
        var report=new AsaReport(game,[Map(2827030,9*gb),Map(3675020,12*gb)],[]);
        var item=new AsaItem("map",new("map",8*gb,[],2827030),new(1,1,1,8*gb,222),3*gb,null,true,true,false,false);
        var fixedSizes=AsaFiles.AdjustMapSizes(report,[item,item with{Package=new("old",8*gb,[])}]);
        Assert(fixedSizes.Plan([2827030]).Space==4*gb&&fixedSizes.Plan([2827030]).LessWork==9*gb,"actual map savings separate from processing");
        Assert(fixedSizes.Suggest(8*gb).SetEquals([3675020u])&&fixedSizes.Suggest(19*gb).Count==2,"avoid suggesting a compressed map that's too small");
        Assert(AsaFiles.AdjustMapSizes(fixedSizes,[item]).Plan([2827030]).Space==4*gb,"do not deduct savings twice");

        // Drive the real transfer through low space, retry, stop and resume without filling a user's disk.
        string dir=Fixture(root);
        try{
            var lib=new Library(dir);
            Directory.CreateDirectory(lib.Apps);
            var data=new byte[1<<20];
            new Random(19).NextBytes(data.AsSpan(0,230000));
            byte[] digest=SHA1.HashData(data);
            var payload=file with{Length=data.Length,Digest=digest,Chunks=[new(digest,0,0,(uint)data.Length,(uint)data.Length)]};
            var plan=new TransferPlan(pick,7,[new(pick.Items[0],42,data.Length,data.Length,pick.Branch.Id())],[payload],[]);
            long free=gb;
            int reads=0,checksAfter=0;
            var safety=new Safety(16L<<20,1);
            Task<int> Fetch(uint id,DepotManifest.ChunkData block,byte[] bytes,CancellationToken ct){
                data.CopyTo(bytes,0);
                Interlocked.Increment(ref reads);
                Interlocked.Exchange(ref free,safety.Reserve+(1L<<20));
                return Task.FromResult(data.Length);
            }
            long CheckFree()=>Interlocked.Read(ref free);
            void Idle()=>Interlocked.Increment(ref checksAfter);
            TaskCompletionSource<Meter> Signal()=>new(TaskCreationOptions.RunContinuationsAsynchronously);
            var first=Signal();var second=Signal();
            int holds=0;
            using var job=new Job(m=>{
                if(m.MissingDisk>0)(Interlocked.Increment(ref holds)==1?first:second).TrySetResult(m);
            });
            var attempt=new Transfer(lib,plan,job,safety,Fetch,Idle,CheckFree).RunAsync();
            var info=await first.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert(job.IsPaused&&!attempt.IsCompleted&&info.MissingDisk==8L<<20&&info.Done==data.Length,"pause after download before packing");
            Assert(!File.Exists(lib.Acf)&&!Directory.Exists(lib.Game)&&Directory.GetFiles(lib.Parts).Length==1,"nothing handed to Steam while short");
            job.Pause(false);
            await second.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert(job.IsPaused&&reads==1&&checksAfter==0,"retry while low never fetches the file again");
            Interlocked.Exchange(ref free,gb);
            Assert(job.IsPaused&&!attempt.IsCompleted,"space becoming available never restarts by itself");
            job.Pause(false);
            var done=await attempt.WaitAsync(TimeSpan.FromSeconds(10));
            Assert(checksAfter==1&&reads==1&&done.Receipts.Count==1,"recheck library before continuing once");
            Assert(File.ReadAllBytes(Path.Combine(lib.Stage,file.Name)).SequenceEqual(data),"same content after live retry");
            Interlocked.Exchange(ref free,1);
            var stopSignal=Signal();
            using var stop=new Job(m=>{if(m.MissingDisk>0)stopSignal.TrySetResult(m);});
            var cancel=new Transfer(lib,plan,stop,safety,Fetch,Idle,CheckFree).RunAsync();
            await stopSignal.Task.WaitAsync(TimeSpan.FromSeconds(5));
            stop.Cancel();
            try{await cancel.WaitAsync(TimeSpan.FromSeconds(5));throw new Exception("cancel ignored");}
            catch(OperationCanceledException){Assert(!File.Exists(lib.Acf)&&reads==1,"stop during a disk hold");}
            using var changed=new Job(_=>{});
            var invalid=new Transfer(lib,plan,changed,safety,Fetch,()=>throw new IOException("busy"),CheckFree).RunAsync();
            Assert(changed.IsPaused,"pause before writes when the disk is already low");
            Interlocked.Exchange(ref free,gb);
            changed.Pause(false);
            try{await invalid.WaitAsync(TimeSpan.FromSeconds(5));throw new Exception("Steam activity ignored");}
            catch(IOException e){Assert(e.Message=="busy"&&!Directory.Exists(lib.Game),"do not continue if Steam restarted");}
            using var resumed=new Job(_=>{});
            var verified=await new Transfer(lib,plan,resumed,safety,Fetch,Idle,CheckFree).RunAsync().WaitAsync(TimeSpan.FromSeconds(10));
            Assert(verified.Receipts.Count==1&&reads==1,"fresh session reuses the full staged file");
        }finally{EndFixture(root,dir);}
        Console.WriteLine($"PASS {checks} disk space and transfer checks");
    }
}
