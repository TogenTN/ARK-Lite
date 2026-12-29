using ArkLite;
using ArkLite.Delta;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;

internal static partial class Program
{
    // The input library is read-only throughout. Use a separate private library
    // with a dummy owner, no valid executable, and no Steam client registration.
    static void Compress27(string root,string client,bool survey)
    {
        string dir=Path.GetFullPath(root);
        PathRules.RequireNtfs(dir);PathRules.CheckNoLinks(dir);
        if(dir.StartsWith(@"C:\",StringComparison.OrdinalIgnoreCase)||dir.Split('\\').Contains("steamapps",StringComparer.OrdinalIgnoreCase)||
            dir.Contains("steamlibrary",StringComparison.OrdinalIgnoreCase))throw new IOException("Choose a scratch directory outside Steam and C.");
        var libraries=SteamFiles.Libraries(client);
        if(libraries.Any(l=>dir.StartsWith(Path.TrimEndingDirectorySeparator(l.Root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)))
            throw new IOException("Use a scratch directory outside Steam.");
        var timer=Stopwatch.StartNew();
        var installed=AsaInstall.Find(libraries)??throw new IOException("No ASA");
        var marker=PatchLedger.Digest(installed.Lib.Acf);
        void Guard()
        {
            if(!installed.Ready||AsaInstall.Active()||installed.Lib.IsTransferring||PatchLedger.Pending(installed.Lib)||
                PatchLedger.Digest(installed.Lib.Acf)!=marker)throw new IOException("Installation changed");
        }
        Guard();
        var report=AsaCompare.Scan(installed,client,default);
        var real=AsaFiles.Inspect(report,default);
        var quick=real.Select(AsaAction.Quick);
        var large=real.Select(AsaAction.Space);
        Console.WriteLine($"Eligible quick {quick.Length} ({quick.Sum(x=>x.Size)} B), large {large.Length} ({large.Sum(x=>x.Size)} B).");
        var data=new byte[4<<20];
        long total=0;
        string Read(AsaItem src,FileStream? target,out long zero)
        {
            Guard();zero=0;
            string f=PathRules.FileUnder(installed.Root,src.Relative);
            PathRules.CheckNoLinks(f);
            using var input=new FileStream(f,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,1,FileOptions.SequentialScan);
            Assert(Storage.EnsureLocation(input.SafeFileHandle,f)==src.Stamp,"source stable on entry");
            using var check=IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
            using var independent=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            for(long pos=0;pos<input.Length;pos+=data.Length){
                if(pos%(4L<<30)==0)Guard();
                var span=data.AsSpan(0,(int)Math.Min(data.Length,input.Length-pos));
                input.ReadExactly(span);check.AppendData(span);independent.AppendData(span);
                if(src.Large&&SparseStream.ZeroBlocks(span,pos) is {} gaps)
                    foreach(var (start,end) in gaps)zero+=end-start;
                if(target!=null)target.Write(span);
            }
            total+=input.Length;
            Assert(check.GetHashAndReset().SequenceEqual(src.Package.Hash),"Steam hash on original "+src.Relative);
            Assert(Storage.EnsureLocation(input.SafeFileHandle,f)==src.Stamp,"source stable on exit");
            return Convert.ToHexString(independent.GetHashAndReset());
        }
        if(survey){
            long possible=0;
            foreach(var item in large.OrderBy(f=>f.Size)){
                Read(item,null,out long bytes);possible+=bytes;
                Console.WriteLine($"Verified {item.Size} B, eligible aligned empty blocks {bytes} B at {timer.Elapsed}");
            }
            Guard();
            Console.WriteLine($"PASS large read-only survey of {large.Length} files ({total} B). Aligned zero bytes {possible}. No writes. Time {timer.Elapsed}.");
            return;
        }
        var payload=PatchIndex.Installed(client,installed,default);
        var sample=quick.Concat(large.Take(1)).ToArray();
        Assert(sample.Length>0,"no eligible packages");
        Storage.RequireSpace(dir,sample.Sum(x=>x.Size)+sample.Max(x=>x.Size)+Storage.GiB);
        var lab=Fixture(dir);
        try{
            var lib=new Library(lab,AsaInstall.Id);
            var paks=Path.Combine(lib.Game,AsaInstall.Packages);Directory.CreateDirectory(paks);
            var stub=Path.Combine(lib.Game,AsaCatalog.Exe);Directory.CreateDirectory(Path.GetDirectoryName(stub)!);
            File.WriteAllText(stub,"non-executable fixture");
            File.WriteAllText(lib.Acf,Handover.Metadata(payload,Case27.Owner));
            var mirror=AsaInstall.Read(lib)??throw new IOException("missing detached library");
            Assert(mirror.Ready&&mirror.Root.StartsWith(lab+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),"separate mirror");
            var expected=new Dictionary<string,string>();long empty=0;
            foreach(var item in sample){
                var path=PathRules.FileUnder(mirror.Root,item.Relative);
                if(item.Large)Assert(SparseStream.Create(path),"sparse test target");
                using var output=new FileStream(path,item.Large?FileMode.Open:FileMode.CreateNew,FileAccess.Write,FileShare.None);
                expected.Add(item.Relative,Read(item,output,out var zero));empty+=zero;
                output.Flush(true);
            }
            var detached=report with{Game=mirror};
            AsaList Scan()=>AsaFiles.Inspect(detached,default);
            void Verify()
            {
                foreach(var (relative,hash) in expected){
                    Guard();
                    using var f=SingleFile.OpenStable(PathRules.FileUnder(mirror.Root,relative));
                    Assert(Bytes.Check(f,f.Length,HashAlgorithmName.SHA256)==hash,"verified "+relative);
                }
            }
            var initial=Scan();
            Assert(initial.Files.Length==sample.Length&&initial.Select(AsaAction.Quick).Length==quick.Length,"same package selection on copies");
            using var job=new Job(_=>{});
            var a=AsaFiles.Apply(initial,AsaAction.Quick,[lib],job);
            Console.WriteLine($"Quick changed {a.Changed} of {quick.Length}, measured savings {a.Saved} B at {timer.Elapsed}");
            var after=Scan();
            Console.WriteLine($"Fresh scan reports {after.Saved} B, actual allocation delta {initial.Files.Sum(f=>f.Disk)-after.Files.Sum(f=>f.Disk)} B, owned {after.Files.Count(f=>f.Owned)} files, still selected {after.Select(AsaAction.Quick).Length}.");
            foreach(var f in after.Select(AsaAction.Quick))Console.WriteLine($"Eligible again {f.Package.Name}, size {f.Size}, allocated {f.Disk}");
            Assert(initial.Files.Sum(f=>f.Disk)-after.Files.Sum(f=>f.Disk)==a.Saved,"reported physical change");
            Assert(after.Select(AsaAction.Quick).Length==0,"avoid reprocessing on second click");
            var b=AsaFiles.Apply(after,AsaAction.Space,[lib],job);
            Console.WriteLine($"Large test expected empty {empty} B, measured savings {b.Saved} B at {timer.Elapsed}");
            var packed=Scan();
            Assert(initial.Files.Sum(f=>f.Disk)-packed.Files.Sum(f=>f.Disk)==a.Saved+b.Saved&&packed.Select(AsaAction.Space).Length==0,"remember sparse result");
            Assert(Math.Abs(b.Saved-empty)<=SparseStream.Unit,"aligned holes match disk usage");
            Verify();
            var back=AsaFiles.Apply(packed,AsaAction.Restore,[lib],job);
            Console.WriteLine($"Restored files {back.Changed}, net allocation change {back.Saved+a.Saved+b.Saved} B");
            Assert(Scan().Saved==0&&back.Changed==a.Changed+b.Changed&&back.Saved==-a.Saved-b.Saved,"restore original allocation");
            Verify();Guard();
            Assert(AsaFiles.Inspect(report,default).Files.SequenceEqual(real.Files),"no changes to original files or compression markers");
            Assert(after.Saved==a.Saved&&packed.Saved==a.Saved+b.Saved,"space counter matches on-disk allocation");
            Console.WriteLine($"PASS compression and restore {sample.Length} files ({total} B). SHA-256 equality and unchanged originals. {checks} checks at {timer.Elapsed}.");
        }finally{EndFixture(dir,lab);}
    }
}
