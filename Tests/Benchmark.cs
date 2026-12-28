using ArkLite;
using System.IO;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

internal static partial class Program
{
    static void Benchmark(string folder,int repeat)
    {
        var app=SteamFiles.Libraries(SteamFiles.Root()).Select(Installed.Read).First(i=>i?.Complete==true)!;
        using var job=new Job(_=>{});
        string? originalHash=null;
        var rows=new List<(bool original,double ms,long bytes)>();
        for(int i=0;i<(repeat+1)*2;i++){
            bool original=(i%4 is 0 or 3);
            GC.Collect();
            long first=GC.GetTotalAllocatedBytes(true);
            var time=Stopwatch.StartNew();
            var result=original?OriginalScanner.Analyze(app,job):Maintenance.Analyze(app,job);
            time.Stop();
            long bytes=GC.GetTotalAllocatedBytes(true)-first;
            using var digest=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach(var c in result.Files.OrderBy(x=>x.Relative,StringComparer.Ordinal)){
                digest.AppendData(Encoding.UTF8.GetBytes($"{c.Relative}\t{c.Length}\t{c.Disk}\t{c.Packed}\t{c.Owner}\n"));
            }
            string hash=Convert.ToHexString(digest.GetHashAndReset());
            originalHash??=hash;
            Assert(hash==originalHash,"same file list, size and compression state");
            if(i>=2)rows.Add((original,time.Elapsed.TotalMilliseconds,bytes));
            Console.WriteLine(FormattableString.Invariant($"{(i<2?"warmup":(i/2).ToString())} {(original?"1.0":"1.1")} ms {time.Elapsed.TotalMilliseconds:F1} allocated {bytes} files {result.Files.Count} bytes {result.ToPack} saved {result.Saved} inaccessible {result.Inaccessible} hash {hash}"));
        }
        foreach(bool old in new[]{true,false}){
            var samples=rows.Where(r=>r.original==old).OrderBy(r=>r.ms).ToArray();
            var median=(samples[(samples.Length-1)/2].ms+samples[samples.Length/2].ms)/2;
            Console.WriteLine(FormattableString.Invariant($"v{(old?"1.0":"1.1")} median_ms {median:F1} average_allocated_bytes {samples.Average(z=>z.bytes):F0}"));
        }
        string p=Path.Combine(folder,"probe-"+Guid.NewGuid().ToString("N")+".test");
        File.WriteAllBytes(p,new byte[65536]);
        try{
            using var f=SingleFile.OpenStable(p);
            for(int i=0;i<100;i++)Storage.EnsureLocation(f.SafeFileHandle,p);
            GC.Collect();
            var sw=Stopwatch.StartNew();
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<4000;i++)Storage.EnsureLocation(f.SafeFileHandle,p);
            long per=(GC.GetAllocatedBytesForCurrentThread()-start)/4000;
            Console.WriteLine(FormattableString.Invariant($"checks 4000 ms {sw.Elapsed.TotalMilliseconds:F1} bytes_per_check {per}"));
        }finally{File.Delete(p);}
    }
}
