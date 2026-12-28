using System.IO;
using System.Security.Cryptography;
using ArkLite;
internal static partial class Program
{
    static async Task SparseChecks26(string dir)
    {
        using var job=new Job(_=>{});
        var rnd=new Random(2611);
        const int u=SparseStream.Unit;
        byte[] block=new byte[u*10+1387];
        rnd.NextBytes(block.AsSpan(0,216));
        rnd.NextBytes(block.AsSpan(9*u+107));
        string high=Path.Combine(dir,"high.bin");
        Assert(SparseStream.Create(high),"NTFS supports sparse downloads");
        const long offset=202_843_583_712;
        using(var stream=new FileStream(high,FileMode.Open,FileAccess.ReadWrite,FileShare.None,1,FileOptions.Asynchronous)){
            var h=stream.SafeFileHandle;
            long skip=await SparseStream.WriteAsync(h,block,offset,0,job.Token);
            Assert(skip>=6*u&&skip<block.Length,"unaligned zero run");
            byte[] copy=new byte[block.Length];
            int n=await RandomAccess.ReadAsync(h,copy,offset);
            Assert(n==block.Length&&block.SequenceEqual(copy),"stream content above 200 GB");
            byte[] previous=Enumerable.Repeat((byte)0xAC,u*2).ToArray();
            await RandomAccess.WriteAsync(h,previous,0);
            byte[] empty=new byte[previous.Length];
            Assert(await SparseStream.WriteAsync(h,empty,0,stream.Length,job.Token)==0,"stale resume overwritten");
            Assert(await RandomAccess.ReadAsync(h,previous,0)==empty.Length&&previous.SequenceEqual(empty),"stale data zeroed");
            Assert(await SparseStream.WriteAsync(h,empty,offset+block.Length,0,job.Token)>=u,"terminal zero block");
            stream.SetLength(offset+block.Length+empty.Length);
            stream.Flush(true);
        }
        Assert(Storage.Allocated(high)<4<<20,"no full-size allocation for sparse high range");
        Console.WriteLine($"sparse stream test length={new FileInfo(high).Length} bytes allocated={Storage.Allocated(high)}");
        string whole=Path.Combine(dir,"test.bin");
        byte[] body=new byte[32*1024*1024+517];
        for(int i=0;i<body.Length;i+=8*u)rnd.NextBytes(body.AsSpan(i,Math.Min(u+175,body.Length-i)));
        Assert(SparseStream.Create(whole),"fresh sparse fixture");
        using(var f=new FileStream(whole,FileMode.Open,FileAccess.Write,FileShare.None)){f.Write(body);f.Flush(true);}
        var sha=SHA1.HashData(body);
        long before=Storage.Allocated(whole);
        long Run(byte[] digest,bool restore,Action? idle=null)
        {
            using var f=new FileStream(whole,FileMode.Open,FileAccess.ReadWrite,FileShare.None,1);
            return SparseStream.Reclaim(f,digest,restore,job,_=>{},idle??(()=>{}));
        }
        bool denied=false;
        try{Run(new byte[20],false);}catch(InvalidDataException){denied=true;}
        Assert(denied&&Storage.Allocated(whole)==before,"wrong Steam hash stops before first write");
        denied=false;
        try{Run(sha,false,()=>throw new IOException());}catch(IOException){denied=true;}
        Assert(denied&&Storage.Allocated(whole)==before,"Steam busy stops before first write");
        Assert(Run(sha,false)>0&&Storage.Allocated(whole)<before/2,"zeros deallocated");
        Assert(File.ReadAllBytes(whole).SequenceEqual(body),"sparse identical");
        long packed=Storage.Allocated(whole);
        Assert(Run(sha,true)>0&&Storage.Allocated(whole)>=before,"sparse materialized");
        Assert(File.ReadAllBytes(whole).SequenceEqual(body),"identical after materialization");
        Console.WriteLine($"sparse round trip {before} -> {packed} -> {Storage.Allocated(whole)}");
    }
    static async Task AsaProbe26(string root,string libraryRoot)
    {
        var install=AsaInstall.Read(new Library(libraryRoot))??throw new IOException("no ASA");
        install.CheckIdle([]);PathRules.RequireNtfs(root);
        Assert(!root.StartsWith(install.Lib.Apps,StringComparison.OrdinalIgnoreCase),"isolated lab");
        var dir=Fixture(root);
        try{
            await SparseChecks26(dir);
            string file=Path.Combine(dir,"sample.ucas");
            Assert(SparseStream.Create(file),"sample file");
            using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using(var src=SingleFile.OpenStable(Path.Combine(install.Paks,"pakchunk0-Windows.ucas")))
            using(var dest=new FileStream(file,FileMode.Open,FileAccess.ReadWrite,FileShare.None,1,FileOptions.Asynchronous)){
                byte[] sample=new byte[2<<20];
                for(int i=0;i<128;i++){
                    src.Position=Math.Clamp(((2*i+1)*src.Length/256)/65536*65536,0,src.Length-sample.Length);
                    src.ReadExactly(sample);hash.AppendData(sample);
                    await SparseStream.WriteAsync(dest.SafeFileHandle,sample,i*(long)sample.Length,0,CancellationToken.None);
                }
                dest.SetLength(128L*sample.Length);dest.Flush(true);
            }
            using var check=SingleFile.OpenStable(file);
            Assert(hash.GetHashAndReset().SequenceEqual(SHA256.HashData(check)),"real sample unchanged");
            Console.WriteLine($"ASA sample length={check.Length} disk={Storage.Allocated(file)} reduction={100*(1.0-(double)Storage.Allocated(file)/check.Length):0.00}%");
        }finally{EndFixture(root,dir);}
    }
}
