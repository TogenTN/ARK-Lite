using ArkLite;
using System.Buffers;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;

internal static partial class Program
{
    static async Task VerifyDownload27(string root)
    {
        var scratch=Fixture(root);
        try{
            string path=Path.Combine(scratch,"verification.bin");
            byte[] sample=new byte[(5<<20)+431];
            new Random(8928).NextBytes(sample);
            await File.WriteAllBytesAsync(path,sample);
            byte[] expected=SHA1.HashData(sample);
            using var file=SingleFile.OpenStable(path,out _,asynchronous:true);
            using(var job=new Job(_=>{})){
                var paused=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var reading=Hashing.DownloadHash(file,file.Length,job,job.Token,bytes=>{
                    if(bytes<(1<<20)||paused.Task.IsCompleted)return;
                    job.Pause(true);paused.SetResult(true);
                }).AsTask();
                await paused.Task.WaitAsync(TimeSpan.FromSeconds(15));
                Assert(job.IsPaused&&!reading.IsCompleted,"pause between reads");
                job.Pause(false);
                Assert((await reading).SequenceEqual(expected),"same hash after pause and a partial final buffer");
            }
            using(var cancel=new Job(_=>{})){
                try{
                    await Hashing.DownloadHash(file,file.Length,cancel,cancel.Token,_=>cancel.Cancel());
                    throw new Exception("verification ignored cancellation");
                }catch(OperationCanceledException){Assert(cancel.Token.IsCancellationRequested,"hash check can stop");}
            }
            using var retry=new Job(_=>{});
            Assert((await Hashing.DownloadHash(file,file.Length,retry,retry.Token,_=>{})).SequenceEqual(expected),"restart from zero using same handle");
            try{
                await Hashing.DownloadHash(file,file.Length+1,retry,retry.Token,_=>{});
                throw new Exception("accepted a truncated input");
            }catch(EndOfStreamException){Assert(true,"unexpected EOF");}
        }finally{EndFixture(root,scratch);}
    }
    // Generated, non-aligned file. Identical bytes, verification and handle flags
    // in each measurement. Switch the order to avoid always timing one mode first.
    static async Task HashSpeed27(string root)
    {
        var scratch=Fixture(root);
        try{
            var path=Path.Combine(scratch,"block.bin");
            var sample=new byte[1<<20];
            new Random(3548).NextBytes(sample);
            using var file=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,1,
                FileOptions.Asynchronous|FileOptions.RandomAccess);
            for(int i=0;i<256;i++)await file.WriteAsync(sample);
            await file.WriteAsync(sample.AsMemory(10,85133));file.Flush(true);
            file.Position=0;
            var expected=await SHA1.HashDataAsync(file);
            using var job=new Job(_=>{});
            using var process=Process.GetCurrentProcess();
            for(int round=0;round<5;round++){
                foreach(var mode in round%2==0?new[]{"serial","stream","pair"}:new[]{"pair","stream","serial"}){
                    long before=GC.GetTotalAllocatedBytes(true);
                    var cpu=process.TotalProcessorTime;
                    var time=Stopwatch.StartNew();
                    byte[] digest;
                    if(mode=="serial")digest=Hashing.Hash(file,HashAlgorithmName.SHA1,job.Token);
                    else if(mode=="stream"){
                        file.Position=0;
                        using var value=IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
                        var data=ArrayPool<byte>.Shared.Rent(2<<20);
                        try{
                            int n;
                            while((n=file.Read(data))>0){job.Token.ThrowIfCancellationRequested();value.AppendData(data,0,n);}
                        }finally{ArrayPool<byte>.Shared.Return(data);}
                        digest=value.GetHashAndReset();
                    }
                    else digest=await Hashing.DownloadHash(file,file.Length,job,job.Token,_=>{});
                    time.Stop();
                    Assert(expected.AsSpan().SequenceEqual(digest),"same full hash");
                    Console.WriteLine(FormattableString.Invariant($"sample={round} {mode} ms={time.Elapsed.TotalMilliseconds:F2} cpu={(process.TotalProcessorTime-cpu).TotalMilliseconds:F1} alloc={GC.GetTotalAllocatedBytes(true)-before}"));
                }
            }
        }finally{EndFixture(root,scratch);}
    }
}
