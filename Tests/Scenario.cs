using System.IO;
using System.Security.Cryptography;
using ArkLite;
using SteamKit2;

internal static partial class Program
{
    static int checks;
    static void Assert(bool value,string label){
        if(!value)throw new InvalidOperationException("FAILED: "+label);
        checks++;
    }
    static async Task Scenario(string sandbox,string? sourceSteam)
    {
        Directory.CreateDirectory(sandbox);
        string run=Path.Combine(sandbox,"check-"+Guid.NewGuid().ToString("N"));
        var lib=new Library(run);Directory.CreateDirectory(lib.Apps);
        var files=new List<Payload>();
        var blocks=new Dictionary<string,byte[]>();
        var policy=new Safety(16L<<20,2);
        Selection settings=new(Branch.PreAquatica,PackMode.Max,[Catalog.Base]);
        var rnd=new Random(442);
        byte[] Mix(int len){var bytes=new byte[len];rnd.NextBytes(bytes.AsSpan(0,len/4));return bytes;}
        void Add(string name,byte[] bytes) {
            var parts=new List<DepotManifest.ChunkData>();
            for(int i=0;i<bytes.Length;i+=512*1024){
                byte[] block=bytes[i..Math.Min(i+512*1024,bytes.Length)];
                var id=SHA1.HashData(block);blocks[Convert.ToHexString(id)]=block;
                parts.Add(new(id,0,(ulong)i,(uint)block.Length,(uint)block.Length));
            }
            files.Add(new(Catalog.Base,name,bytes.Length,bytes.Length==0?new byte[20]:SHA1.HashData(bytes),parts.ToArray()));
        }
        Add(Catalog.Exe,Mix(200000));
        Add(@"ShooterGame\Content\PrimalEarth\test.uasset",Mix(34*1024*1024));
        Add(@"ShooterGame\SeekFreeContent\Maps\test.umap",Mix(400000));
        Add(@"Engine\Content\materials.uasset",Mix(1500000));
        Add(@"ShooterGame\Config\DefaultGame.ini",Mix(1024*128));
        Add(@"ShooterGame\Content\Mods\123456\not-a-map.uasset",Mix(65536));
        Add(@"ShooterGame\Content\Mods\Ragnarok\Ragnarok.umap",Mix(700000));
        Add(@"ShooterGame\Content\Other\file.log",[]);
        Add(@"ShooterGame\Content\Small\file.uasset",Mix(10));
        Add(@"ShooterGame\Content\Проверка\дерево.uasset",Mix(76000));
        if(!string.IsNullOrWhiteSpace(sourceSteam)){
            var active=SteamFiles.Libraries(sourceSteam).Select(Installed.Read).First(x=>x?.Complete==true)!;
            using var reader=File.OpenRead(Path.Combine(sourceSteam,"depotcache",$"346111_{active.Depots[346111]}.manifest"));
            var genuine=DepotManifest.Deserialize(reader);
            var samples=genuine.Files!.Where(x=>x.TotalSize is >1050000 and <3800000 &&
                x.FileName.EndsWith(".uasset",StringComparison.OrdinalIgnoreCase)).Take(12);
            foreach(var f in samples){
                var path=PathRules.FileUnder(active.Lib.Game,f.FileName);
                PathRules.CheckNoLinks(path);
                using var input=File.OpenRead(path);
                Assert(SHA1.HashData(input).SequenceEqual(f.FileHash!),"local Steam file SHA-1");
                foreach(var c in f.Chunks){
                    input.Position=(long)c.Offset;
                    var block=new byte[c.UncompressedLength];input.ReadExactly(block);
                    Assert(SHA1.HashData(block).SequenceEqual(c.ChunkID!),"Steam chunk SHA-1");
                    blocks[Convert.ToHexString(c.ChunkID!)]=block;
                }
                files.Add(new(346111,f.FileName,(long)f.TotalSize,f.FileHash!,f.Chunks.OrderBy(c=>c.Offset).ToArray()));
            }
        }
        long bytesTotal=files.Sum(x=>x.Length);
        var plan=new TransferPlan(settings,1,[new(Catalog.Packs[0],2,bytesTotal,bytesTotal,settings.Branch.Id())],
            files.OrderByDescending(x=>x.Length).ToArray(),[@"ShooterGame\Content"]);
        int fetched=0;
        Task<int> Read(uint depot,DepotManifest.ChunkData chunk,byte[] dst,CancellationToken cancel){
            var src=blocks[Convert.ToHexString(chunk.ChunkID!)];
            src.CopyTo(dst,0);Interlocked.Increment(ref fetched);return Task.FromResult(src.Length);
        }
        using var job=new Job(_=>{});
        using(var partial=new Job(_=>{})){
            int samplesRead=0;
            async Task<int> Broken(uint d,DepotManifest.ChunkData c,byte[] b,CancellationToken ct){
                var n=await Read(d,c,b,ct);if(Interlocked.Increment(ref samplesRead)==14)b[0]^=1;return n;
            }
            bool refused=false;
            try{await new Transfer(lib,plan,partial,policy,Broken).RunAsync();}catch(InvalidDataException){refused=true;}
            Assert(refused&&!File.Exists(lib.Acf)&&!Directory.Exists(lib.Game),"damaged network blocks never published");
        }
        using(var cancelJob=new Job(_=>{})){
            int original=fetched;
            async Task<int> Interrupt(uint d,DepotManifest.ChunkData c,byte[] b,CancellationToken ct){
                var n=await Read(d,c,b,ct);if(fetched-original>=10)cancelJob.Cancel();return n;
            }
            try{await new Transfer(lib,plan,cancelJob,policy,Interrupt).RunAsync();}catch(OperationCanceledException){}
            Assert(!File.Exists(lib.Acf)&&!Directory.Exists(lib.Game)&&Directory.Exists(lib.Parts),"cancel preserves partial download");
        }
        job.Pause(true);
        int lastReads=fetched;
        var resume=new Transfer(lib,plan,job,policy,Read).RunAsync();
        await Task.Delay(60);
        Assert(lastReads==fetched&&!resume.IsCompleted,"pause prevents transfer");
        job.Pause(false);
        var result=await resume;
        Assert(fetched-lastReads<files.Sum(x=>x.Chunks.Length),"resume saved work");
        Assert(result.Outcome.Saved>0 && result.Receipts.Count==files.Count,"compressed transfer");
        var again=new Transfer(lib,plan,job,policy with {Parallelism=1},(a,b,c,d)=>throw new Exception("download repeated on resume"));
        var second=await again.RunAsync();
        Assert(second.Receipts.Count==files.Count,"complete resume needs no network");
        string unknown=Path.Combine(lib.Stage,"unrelated.dat");File.WriteAllText(unknown,"a");
        bool protectedExtra=false;
        try{Handover.Publish(lib,plan,1,result.Receipts,job,()=>{});}catch(IOException){protectedExtra=true;}
        Assert(protectedExtra&&!File.Exists(lib.Acf),"reject extra file");File.Delete(unknown);
        Handover.Publish(lib,plan,1,result.Receipts,job,()=>{});
        var install=Installed.Read(lib)!;
        Assert(install.Complete&&install.Matches(settings)&&install.Raw==bytesTotal,"new library metadata round-trip");
        bool protectedInstall=false;
        try{lib.ReadyForNew();}catch(IOException){protectedInstall=true;}
        Assert(protectedInstall,"block existing game");
        foreach(var f in files){
            var p=PathRules.FileUnder(lib.Game,f.Name);
            using var s=File.OpenRead(p);
            if(f.Length>0)Assert(SHA1.HashData(s).SequenceEqual(f.Digest),"staged integrity");
            if(!PathRules.Eligible(f.Name,f.Length))Assert(Storage.Mode(p)==null,"exclusions");
        }
        string saved=Path.Combine(lib.Game,"ShooterGame","Saved","protected.uasset");
        Directory.CreateDirectory(Path.GetDirectoryName(saved)!);File.WriteAllBytes(saved,Mix(50000));
        var foreign=Path.Combine(lib.Game,"ShooterGame","Content","precompressed.uasset");
        File.WriteAllBytes(foreign,Mix(1024*256));
        using(var file=File.OpenRead(foreign))Storage.Pack(file.SafeFileHandle,PackMode.Max);
        void Equivalent(Scan optimized){
            var baseline=OriginalScanner.Analyze(install,job);
            Assert(baseline.Inaccessible==optimized.Inaccessible&&baseline.Saved==optimized.Saved&&
                baseline.Files.OrderBy(f=>f.Relative).SequenceEqual(optimized.Files.OrderBy(f=>f.Relative)),
                "batch scanner matches individual queries including WOF mode and ownership");
        }
        var summary=Maintenance.Analyze(install,job);Equivalent(summary);
        Assert(summary.Owned>0&&summary.RestoreNeed>0,"journal membership");
        var undone=await Maintenance.ChangeAsync(summary,PackMode.Max,true,job,policy);
        Assert(undone.Changed==summary.Owned&&undone.Saved<0,"restore");
        foreach(PackMode m in Catalog.Modes){
            var sc=Maintenance.Analyze(install,job);Equivalent(sc);
            var done=await Maintenance.ChangeAsync(sc,m,false,job,m==PackMode.Balanced?policy with{Parallelism=1}:policy);
            Assert(done.Changed>0 && done.Saved>0,"mode "+m);
            Assert(Storage.Mode(saved)==null,"never change saves");
            Assert(Storage.Mode(foreign)==PackMode.Max,"never change outside journal");
            bool noSpace=false;
            var sc2=Maintenance.Analyze(install,job);Equivalent(sc2);
            try{await Maintenance.ChangeAsync(sc2,m,true,job,new Safety(Storage.Free(run)+Storage.GiB,1));}catch(IOException){noSpace=true;}
            Assert(noSpace,"insufficient space blocks restore");
            var back=await Maintenance.ChangeAsync(sc2,m,true,job,policy);
            Assert(back.Changed==done.Changed&&back.Saved==-done.Saved,"reversible space "+m);
        }
        foreach(var f in files.Where(p=>p.Length>0)){
            using var fin=File.OpenRead(PathRules.FileUnder(lib.Game,f.Name));
            Assert(SHA1.HashData(fin).SequenceEqual(f.Digest),"restored SHA-1");
        }
        foreach(var evil in new[]{@"..\escape",@"C:\dir\file",@"\\server\share",@"Engine\file:ads",@"mods\foo. ",@"Mods\LPT3.bin",@"Mods\..\Saved",@"Mods\foo//x"}){
            bool refused=false;try{PathRules.FileUnder(run,evil);}catch(InvalidDataException){refused=true;}Assert(refused,"bad path "+evil);
        }
        var master=File.ReadAllText(lib.Acf);
        File.WriteAllText(lib.Acf,master.Replace("\"StateFlags\"\t\t\"4\"","\"StateFlags\"\t\t\"6\""));
        bool updating=false;try{SteamFiles.EnsureQuiet(install);}catch(IOException){updating=true;}
        Assert(updating,"Steam updating");
        Console.WriteLine($"PASS {checks} assertions, {plan.Files.Length} files {plan.Logical} bytes, {result.Outcome.Saved} saved, {fetched} reads");
        // Remove only regular files from the unique disposable fixture under the test working directory.
        if(Path.GetFullPath(run).StartsWith(Path.GetFullPath(sandbox)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)
            && Path.GetFileName(run).StartsWith("check-") && Guid.TryParseExact(Path.GetFileName(run)[6..],"N",out _)){
            PathRules.CheckNoLinks(run);
            foreach(string item in Directory.EnumerateFileSystemEntries(run,"*",SearchOption.AllDirectories))
                if(File.GetAttributes(item).HasFlag(FileAttributes.ReparsePoint))throw new IOException("Test directory contains a link.");
            Directory.Delete(run,true);
        }
    }
}
