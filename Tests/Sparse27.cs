using ArkLite;
using ArkLite.Delta;
using System.IO;
using System.Diagnostics;
using System.Security.Cryptography;
using SteamKit2;

internal static partial class Program
{
    static void Sparse27(string root)
    {
        var clock=Stopwatch.StartNew();
        using var x=new Case27(root);
        using var job=new Job(_=>{});
        const int MiB=1<<20, width=5201;
        const long len=(long)MiB*width;
        Storage.RequireSpace(x.Lib.Root,len+(256L<<20));
        var path=x.FileName(Case27.Pack);
        File.Move(path,Path.Combine(x.Lib.Root,"original-fixture"));
        Assert(SparseStream.Create(path),"large sparse support");
        var zero=new byte[MiB];var marker=new byte[MiB];var newer=new byte[MiB];
        new Random(327).NextBytes(marker);new Random(273).NextBytes(newer);
        var hashes=new[]{zero,marker,newer}.Select(v=>SHA1.HashData(v)).ToArray();
        Payload Large(bool forward){
            var parts=new DepotManifest.ChunkData[width];
            using var digest=IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
            using var output=forward?null:new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None,1);
            output?.SetLength(len);
            for(int i=0;i<width;i++){
                int which=i==32||(!forward&&i>=4879&&i<=4888)||(forward&&i>=5141&&i<=5150)?1:forward&&i==5179?2:0;
                var bytes=which==0?zero:which==1?marker:newer;
                long pos=(long)i*MiB;
                parts[i]=new(hashes[which],0,(ulong)pos,(uint)MiB,MiB);
                digest.AppendData(bytes);
                if(which!=0&&output!=null)RandomAccess.Write(output.SafeFileHandle,bytes,pos);
            }
            output?.Flush(true);
            return new(AsaInstall.Base,Case27.Pack,len,digest.GetHashAndReset(),parts);
        }
        TransferPlan Describe(Payload payload,uint build){
            var files=x.Set.Before.Files.Select(item=>item.Name==payload.Name?payload:item).ToArray();
            return x.Set.Before with{Files=files,Build=build,Depots=x.Set.Before.Depots.Select(d=>d with{Gid=build+d.Pack.Depot,
                Size=files.Where(f=>f.Depot==d.Pack.Depot).Sum(f=>f.Length)}).ToArray()};
        }
        var before=Describe(Large(false),115);
        var after=Describe(Large(true),116);
        File.WriteAllText(x.Lib.Acf,Handover.Metadata(before,Case27.Owner));
        string original=PatchLedger.Digest(x.Lib.Acf);
        long allocated=Storage.Allocated(path);
        Assert(allocated<=12L*MiB,"sparse fixture allocation");
        using(var stamp=SingleFile.OpenStable(path,out var id))
        using(var receipt=new Journal(Path.Combine(x.Lib.Work,"sparse-v1.tsv")))
            receipt.Set(Case27.Pack,id,PackMode.Fast);
        int hits=0;
        Task<int> Incoming(uint depot,DepotManifest.ChunkData part,byte[] buffer,CancellationToken ct){
            if(depot!=AsaInstall.Base||!hashes[2].SequenceEqual(part.ChunkID!))throw new InvalidDataException();
            newer.CopyTo(buffer,0);Interlocked.Increment(ref hits);return Task.FromResult(MiB);
        }
        void Owned(TransferPlan snapshot){
            var game=AsaInstall.Read(x.Lib)!;
            var f=snapshot.Files.Single(file=>file.Name==Case27.Pack);
            var row=AsaFiles.Inspect(new(game,[],[new(Path.GetFileName(f.Name),len,f.Digest,f.Depot)]),default).Files.Single(r=>r.Large);
            Assert(row.Owned&&!row.Eligible&&row.Saved>5L*Storage.GiB,"preserved ownership and holes");
            Assert(PatchIndex.Matches(snapshot,game),"correct game build");
        }
        Owned(before);
        Console.WriteLine($"Created {len} bytes, physical {allocated}. {clock.Elapsed}");
        foreach(bool undo in new[]{true,false}){
            var plan=PatchSet.Compare(before,after,p=>PatchSet.OnDisk(x.Lib,p));
            var change=plan.Changes.Single();
            Assert(change.Delta!=null&&plan.Network==MiB,"only one missing MiB");
            PatchTransaction.Preflight(x.Lib,plan,default);
            using(var book=PatchLedger.Begin(x.Lib,plan,original)){
                try{
                    new PatchTransaction(book,job,()=>{},(point,i,step)=>{
                        if(point=="Writing"&&(long)step*Plan.Window>5L*Storage.GiB)throw new Interrupted27();
                    }).Forward(after,Case27.Owner,Incoming,()=>{});
                    throw new Exception("expected interruption beyond 5 GiB");
                }catch(Interrupted27){Console.WriteLine($"Stopped after 5 GiB. {clock.Elapsed}");}
            }
            using(var reopened=PatchLedger.Open(x.Lib)){
                var tx=new PatchTransaction(reopened,job,()=>{});
                if(undo)tx.Undo();else tx.Forward(after,Case27.Owner,Incoming,()=>{});
            }
            Owned(undo?before:after);
            Assert(!PatchLedger.Pending(x.Lib)&&File.ReadAllText(x.FileName(Case27.Guard))=="keep","clean close and saves");
            Assert(Storage.Allocated(path)==allocated+(undo?0:MiB),"no zeros materialized, allocation "+Storage.Allocated(path));
            Assert(undo?PatchLedger.Digest(x.Lib.Acf)==original:hits==2,"correct download count after resume");
            Console.WriteLine($"Verified {(undo?"old":"new")} build. Physical {Storage.Allocated(path)} B. {clock.Elapsed}");
        }
        Console.WriteLine($"PASS {checks} large sparse-file assertions after {clock.Elapsed}");
    }
}
