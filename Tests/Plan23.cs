using ArkLite;
using System.IO;
using System.Security.Cryptography;

internal static partial class Program
{
    static async Task PlanChecks23(string root)
    {
        var normal=Safety.Standard;
        Assert(PackPlan.For(normal,false,DriveClass.Solid,8)==new PackPlan(3,6),"mixed SSD");
        var quick=PackPlan.For(normal,false,DriveClass.Solid,8,PackMode.Fast);
        Assert(quick==new PackPlan(6,6),"parallel fast jobs on SSD");
        Assert(PackPlan.For(normal,false,DriveClass.Solid,6,PackMode.Fast)==new PackPlan(4,6),"six CPUs");
        Assert(PackPlan.For(normal,false,DriveClass.Solid,4,PackMode.Fast)==new PackPlan(3,4),"four CPUs");
        Assert(PackPlan.For(normal,false,DriveClass.Rotating,8,PackMode.Fast)==new PackPlan(1,1),"no extra HDD work");
        Assert(PackPlan.For(Safety.For(true),false,DriveClass.Solid,8,PackMode.Fast)==new PackPlan(1,1),"quiet fast");
        var heads=Enumerable.Range(0,6).Select(i=>new Candidate("test",100L<<20,100L<<20,null,null)).ToArray();
        Assert(quick.Within(heads,0,348L<<20).Large==3&&quick.Within(heads,0,(348L<<20)-1).Large==2,"concurrency obeys exact disk budget");
        Assert(quick.Within(heads,0,0).Large==1&&quick.Required(heads,0)==648L<<20,"insufficient space falls back to one");
        Assert(PackPlan.For(normal,false,DriveClass.Rotating,8)==new PackPlan(1,1),"rotating drive");
        Assert(PackPlan.For(normal,false,DriveClass.Unknown,8)==new PackPlan(3,3),"unknown drive");
        Assert(PackPlan.For(normal,false,DriveClass.Solid,1)==new PackPlan(1,1),"single core");
        Assert(PackPlan.For(normal,false,DriveClass.Solid,2)==new PackPlan(2,2),"limited cores");
        Assert(PackPlan.For(Safety.For(true),false,DriveClass.Solid,8)==new PackPlan(1,1),"quiet overrides automatic");
        Assert(PackPlan.For(normal,true,DriveClass.Solid,8)==new PackPlan(3,3),"restore unchanged");
        Assert(PackPlan.Detect("relative")==DriveClass.Unknown,"relative paths not queried");
        string fixture=Fixture(root);
        try{
            var lib=new Library(fixture);
            var folder=Directory.CreateDirectory(Path.Combine(lib.Game,@"ShooterGame\Content\Examples")).FullName;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(lib.Game,Catalog.Exe))!);
            File.WriteAllText(Path.Combine(lib.Game,Catalog.Exe),"sample");
            int m=1<<20;
            // A file fitting a single cluster cannot free disk space. Keep both small
            // fixtures compressible even on volumes with 64 KiB allocation units.
            int cluster=Storage.Cluster(folder);
            int unit=Math.Max(32768, Math.Min(4*cluster, m/4));
            Console.WriteLine($"Fixture: NTFS cluster {cluster} bytes, previous item {2*unit} bytes");
            int[] sizes=[unit,2*unit,m,2*m-1,2*m,3*m,8*m-1,8*m,9*m,32*m-1,32*m];
            var hashes=new Dictionary<string,byte[]>();
            var filler=new byte[65536];new Random(5).NextBytes(filler.AsSpan(0,4096));
            for(int i=0;i<sizes.Length;i++){
                string p=Path.Combine(folder,$"test-{i}.uasset");
                using(var stream=File.Create(p))
                    for(int start=0;start<sizes[i];start+=filler.Length)
                        stream.Write(filler,0,Math.Min(filler.Length,sizes[i]-start));
                using var source=File.OpenRead(p);
                hashes[p]=SHA256.HashData(source);
            }
            long bytes=sizes.Sum(n=>(long)n);
            File.WriteAllText(lib.Acf,"\"AppState\" { \"appid\" \"346110\" \"installdir\" \"ARK\" \"StateFlags\" \"4\" \"buildid\" \"12345\" \"SizeOnDisk\" \""+bytes+"\" \"InstalledDepots\" { \"346111\" { \"manifest\" \"1\" } } }");
            var app=Installed.Read(lib)!;
            Meter? last=null;
            using var job=new Job(meter=>last=meter);
            var beforeSpace=SpaceReport.Read(lib.Game,job);
            Assert(beforeSpace.Files==sizes.Length+1 && beforeSpace.Skipped==0 && beforeSpace.Saved==0,"plain folder accounting");
            Assert(new SpaceReport(0,0,0,0).Percent==0,"empty inventory");
            Assert(Catalog.SimpleSize(1_000_000_000)=="1 ГБ" && Catalog.SimpleSize(2_000_000)=="2 МБ","decimal units");
            using(var cancelled=new Job(_=>{})){
                cancelled.Cancel();
                try{SpaceReport.Read(lib.Game,cancelled);throw new Exception("cancelled inventory ran");}
                catch(OperationCanceledException){Assert(true,"read-only scan cancels");}
            }
            var all=Maintenance.Analyze(app,job);
            Assert(all.Files.Count==sizes.Length&&all.Remaining(PackMode.Fast)==bytes,"all input");
            foreach(int floor in new[]{2,8,32}){
                var active=all.LargeOnly(floor);
                long threshold=(long)floor*m;
                Assert(active.IsExpress&&active.MinimumMiB==floor,"flag");
                Assert(active.Files.Select(x=>x.Length).Order().SequenceEqual(sizes.Where(x=>x>=threshold).Select(v=>(long)v)),"exact cutoff");
                Assert(active.DeferredCount==sizes.Count(n=>n<threshold)&&active.Deferred==sizes.Where(n=>n<threshold).Sum(n=>(long)n),"deferred");
                Assert(active.Deferred+active.ToPack==bytes&&active.Used==all.Used,"accounting");
                Rejected(()=>active.LargeOnly(),"no double filtering");
            }
            Rejected(()=>all.LargeOnly(0),"no zero cutoff");
            Rejected(()=>all.LargeOnly(1),"no unlisted cutoff");
            var attempted=all.Files.First(x=>x.Length==m);
            var withNote=all with{NoSavings=new Dictionary<string,PackMode>{{attempted.Relative,PackMode.Fast}}};
            Assert(withNote.LargeOnly().DeferredCount==3,"no-savings entries not deferred");
            Assert(withNote.Remaining(PackMode.Fast)==bytes-m&&all.Remaining(PackMode.Fast)==bytes,"snapshot totals are independent");
            using(var stop=new Job(_=>{})){
                stop.Pause(true);
                var queued=Maintenance.ChangeAsync(all.LargeOnly(),PackMode.Fast,false,stop,normal);
                await Task.Delay(30);Assert(!queued.IsCompleted,"can pause before compression");
                stop.Cancel();
                try{await queued;throw new Exception("Expected cancellation");}catch(OperationCanceledException){}
                Assert(Maintenance.Analyze(app,job).Owned==0,"no mutations after preflight cancel");
            }
            try{await Maintenance.ChangeAsync(all.LargeOnly(),PackMode.Max,false,job,normal);throw new Exception("wrong algorithm");}catch(InvalidOperationException){Assert(true,"mode must be fast");}
            try{await Maintenance.ChangeAsync(all.LargeOnly(),PackMode.Fast,true,job,normal);throw new Exception("partial restore");}catch(InvalidOperationException){Assert(true,"restore uses whole scan");}
            var small=all.Files.First(x=>x.Length==2*unit);
            var previous=await Maintenance.ChangeAsync(all with{Files=[small]},PackMode.Fast,false,job,normal);
            var initial=Maintenance.Analyze(app,job);
            Console.WriteLine($"WOF fixture: changed {previous.Changed}, skipped {previous.Skipped}, owned {initial.Owned}, saved {initial.Saved}, inaccessible {initial.Inaccessible} {previous.Warning}");
            Assert(previous.Changed==1&&previous.Skipped==0&&initial.Owned==1&&initial.Saved>0,"one previous small item");
            var exp=initial.LargeOnly(8);
            Assert(exp.OutsideSaved==initial.Saved&&exp.Used==initial.Used,"savings for excluded files retained");
            var first=await Maintenance.ChangeAsync(exp,PackMode.Fast,false,job,normal);
            Assert(first.Changed==4&&first.Skipped==0&&first.Saved>0&&first.Size==initial.Used-first.Saved,"four files completed");
            Assert(last?.Total==exp.ToPack&&last.Ratio==1&&last.Files==4,"progress excludes deferred");
            var after=Maintenance.Analyze(app,job);
            Assert(after.Owned==5&&after.Used==first.Size&&after.LargeOnly(8).Remaining(PackMode.Fast)==0,"restart accurate");
            var beforeLog=new FileInfo(lib.Journal).Length;
            var skip=await Maintenance.ChangeAsync(after.LargeOnly(8),PackMode.Fast,false,job,normal);
            Assert(skip.Changed==0&&skip.Size==after.Used&&beforeLog==new FileInfo(lib.Journal).Length,"second run avoids work and log");
            var next=after.LargeOnly(2);long already=next.Processed(PackMode.Fast);
            var lower=await Maintenance.ChangeAsync(next,PackMode.Fast,false,job,normal);
            Assert(lower.Changed==3&&last?.Prior==already&&last?.Ratio==1,"smaller cutoff resumes");
            var beforeFull=Maintenance.Analyze(app,job);
            Assert(beforeFull.Owned==8&&beforeFull.Remaining(PackMode.Fast)>0,"small files deferred without marking");
            var final=await Maintenance.ChangeAsync(beforeFull,PackMode.Fast,false,job,normal);
            Assert(final.Changed==3&&final.Saved>0,"full after express");
            var full=Maintenance.Analyze(app,job);
            Assert(full.Owned==sizes.Length&&full.Used==final.Size&&full.Remaining(PackMode.Fast)==0,"all packed");
            foreach(var pair in hashes){
                using var file=File.OpenRead(pair.Key);Assert(SHA256.HashData(file).SequenceEqual(pair.Value),"contents intact");
            }
            var packedSpace=SpaceReport.Read(lib.Game,job);
            Assert(packedSpace.Saved==full.Saved && packedSpace.Plain==beforeSpace.Plain && packedSpace.OnDisk<beforeSpace.OnDisk,"folder and compression totals agree");
            var restored=await Maintenance.ChangeAsync(full,PackMode.Fast,true,job,normal);
            Assert(restored.Changed==sizes.Length&&restored.Size==bytes&&Maintenance.Analyze(app,job).Owned==0,"full restore");
            foreach(var pair in hashes){
                using var file=File.OpenRead(pair.Key);Assert(SHA256.HashData(file).SequenceEqual(pair.Value),"restored");
            }
            var restoredSpace=SpaceReport.Read(lib.Game,job);
            Assert(restoredSpace with {Groups=beforeSpace.Groups}==beforeSpace && restoredSpace.Groups.SequenceEqual(beforeSpace.Groups),"restored folder size");
            bool mismatch=false;
            try{await Maintenance.ChangeAsync(all with{Files=[small with{Length=small.Length+1}]},PackMode.Fast,false,job,normal);}
            catch(IOException){mismatch=true;}
            Assert(mismatch&&Maintenance.Analyze(app,job).Owned==0,"reject changed input");
        }finally{EndFixture(root,fixture);}
        Console.WriteLine("PASS "+checks+" express, drive selection, resume, size and restoration assertions.");
    }
}
