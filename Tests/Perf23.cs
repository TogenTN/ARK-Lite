using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using ArkLite;

internal static partial class Program
{

    // Independent of the local Steam installation. Only newly generated data in Fixture.
    static async Task Speed23(string root,string[] args)
    {
        if(args.Length<3)throw new ArgumentException("speed23 mix|tiny|big|warm 1|2|3|6|auto|express|express8|express32 ...");
        string kind=args[1];
        var selected=PackPlan.Select(Safety.Standard,false,root,PackMode.Fast);
        Console.WriteLine($"Medium {PackPlan.Detect(root)} lanes={selected.Large}/{selected.Small}");
        (int Count,int KiB)[] sizes=kind switch{
            "tiny"=>[(480,48),(32,448)],
            "big"=>[(12,49152)],
            "warm"=>[(8,64),(4,3072)],
            "mix"=>[(180,48),(50,192),(28,512),(24,1280),(22,2560),(26,5120),(3,20480),(4,65536),(2,110592)],
            _=>throw new ArgumentException()
        };
        var block=new byte[1024*1024];
        new Random(2027).NextBytes(block);
        for(int j=0;j<block.Length;j+=4096)block.AsSpan(j,2048).CopyTo(block.AsSpan(j+2048,2048));
        var plan=sizes.SelectMany(z=>Enumerable.Repeat(z.KiB*1024,z.Count)).ToArray();
        new Random(13).Shuffle(plan);
        foreach(string choice in args.Skip(2)){
            int minimum=choice switch{"express"=>2,"express8"=>8,"express32"=>32,_=>0};
            int workers=choice=="auto"||minimum!=0?0:int.Parse(choice);
            if(workers is <0 or >12)throw new ArgumentException("workers");
            var policy=workers==0?Safety.Standard:new Safety(Storage.Reserve,workers);
            string fixture=Fixture(root);
            try{
                var lib=new Library(fixture);
                string dir=Directory.CreateDirectory(Path.Combine(lib.Game,@"ShooterGame\Content\Bench")).FullName;
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(lib.Game,Catalog.Exe))!);
                File.WriteAllText(Path.Combine(lib.Game,Catalog.Exe),"synthetic");
                long total=plan.Sum(n=>(long)n);
                Storage.RequireSpace(root,total*2);
                File.WriteAllText(lib.Acf,"\"AppState\" { \"appid\" \"346110\" \"installdir\" \"ARK\" \"StateFlags\" \"4\" \"buildid\" \"12345\" \"SizeOnDisk\" \""+total+"\" \"InstalledDepots\" { \"346111\" { \"manifest\" \"1\" } } }");
                var app=Installed.Read(lib)!;
                var paths=new List<(string File,byte[] Hash)>();
                for(int i=0;i<plan.Length;i++){
                    string target=Path.Combine(dir,$"sample-{i:D5}.uasset");
                    using var digest=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                        for(int pos=0;pos<plan[i];pos+=block.Length){
                            BitConverter.TryWriteBytes(block.AsSpan(0,4),i);
                            BitConverter.TryWriteBytes(block.AsSpan(4,4),pos);
                            int n=Math.Min(block.Length,plan[i]-pos);
                            output.Write(block,0,n);digest.AppendData(block,0,n);
                        }
                    }
                    paths.Add((target,digest.GetHashAndReset()));
                }
                using var job=new Job(_=>{});
                var input=Maintenance.Analyze(app,job);
                Assert(input.Files.Count==paths.Count&&input.PackedBytes==0,"preflight");
                if(minimum!=0){input=input.LargeOnly(minimum);Assert(input.Files.Count<paths.Count,"express enabled");}
                using var me=Process.GetCurrentProcess();
                double cpu=me.TotalProcessorTime.TotalSeconds;
                var sw=Stopwatch.StartNew();
                var result=await Maintenance.ChangeAsync(input,PackMode.Fast,false,job,policy);
                sw.Stop();
                cpu=me.TotalProcessorTime.TotalSeconds-cpu;
                var timer=Stopwatch.StartNew();
                var outputScan=Maintenance.Analyze(app,job);timer.Stop();
                Assert(result.Skipped==0&&result.Saved>0&&result.Changed==input.Files.Count,"all eligible packed");
                Assert(outputScan.Owned==result.Changed&&outputScan.Saved==result.Saved,"fresh scan agrees");
                foreach(var x in paths){
                    using var file=File.OpenRead(x.File);
                    Assert(SHA256.HashData(file).AsSpan().SequenceEqual(x.Hash),"content identical");
                }
                Console.WriteLine(FormattableString.Invariant($"speed {kind} {choice} files={input.Files.Count}/{plan.Length} MiB={input.ToPack/1048576d:F1} total={total/1048576d:F1} wall={sw.Elapsed.TotalSeconds:F3} rate={input.ToPack/1048576d/sw.Elapsed.TotalSeconds:F2} cpu={cpu:F3} saved={result.Saved} rescan_ms={timer.Elapsed.TotalMilliseconds:F1} hashes={paths.Count}"));
            }finally{EndFixture(root,fixture);}
        }
    }
}
