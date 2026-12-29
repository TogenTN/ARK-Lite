using System.IO;
using ArkLite;
using ArkLite.Delta;
using SteamKit2;

internal static partial class Program
{
    static async Task Partial27(string root)
    {
        foreach(bool compressed in new[]{false,true}){
            using var x=new Case27(root,compressible:compressed);
            var before=Subset(x.Set.Before,x.Set.Before.Files.Where(f=>!f.Name.EndsWith("Remove.dll")).ToArray());
            var after=x.Set.After;
            var lib=new Library(Path.Combine(x.Lib.Root,"partial"),AsaInstall.Id);
            Directory.CreateDirectory(lib.Apps);
            var safety=new Safety(32L<<20,1);
            using var job=new Job(_=>{});
            var download=new Transfer(lib,before,job,safety,x.Fetch,owner:Case27.Owner);
            await download.RunAsync();
            Assert(!File.Exists(lib.Acf)&&!Directory.Exists(lib.Game),"only temporary data");
            string output=PathRules.FileUnder(lib.Stage,Case27.Pack);
            if(compressed)Assert(Storage.Mode(output)==PackMode.Fast,"start with a Windows-compressed data file");
            var id=Identity(output);
            string key=TransferRecord.Existing(lib)!.Key;
            void RejectChange(TransferPlan p,ulong account=Case27.Owner)=>
                new Transfer(lib,p,job,safety,x.Fetch,owner:account).RunAsync().GetAwaiter().GetResult();
            Rejected(()=>RejectChange(after,Case27.Owner+1),"different account may not repurpose files");
            Rejected(()=>RejectChange(after with{Build=before.Build-1}),"no downgrade");
            Rejected(()=>RejectChange(x.Set.Before with{Build=103,Files=[..before.Files.Where(f=>f.Name!=Case27.Pack)]}),"old names not discarded");
            string extra=Path.Combine(lib.Stage,"keep-me.txt");
            File.WriteAllText(extra,"user data");
            Rejected(()=>RejectChange(after),"foreign staging contents");
            Assert(File.ReadAllText(extra)=="user data"&&Identity(output)==id&&TransferRecord.Existing(lib)!.Key==key,"rejections preserved download");
            File.Move(extra,Path.Combine(x.Lib.Root,"keep-me.txt"));
            string other=Path.Combine(x.Lib.Root,"replacement");
            File.Move(output,other);File.Copy(other,output);
            Rejected(()=>RejectChange(after),"same bytes under a different file identity");
            File.Move(output,Path.Combine(x.Lib.Root,"not-mine"));
            File.Move(other,output);
            // Interrupt after a completed file has been returned to partial storage.
            void Interrupt(){
                if(!File.Exists(output)&&TransferRecord.Existing(lib)?.Key==key)throw new IOException("test switch pause");
            }
            Rejected(()=>new Transfer(lib,after,job,safety,x.Fetch,Interrupt,owner:Case27.Owner).RunAsync().GetAwaiter().GetResult(),"stop before recipe replacement");
            Assert(!File.Exists(output)&&TransferRecord.Existing(lib)!.Key==key,"restart from old recipe and already moved parts");
            long wire=0;
            Task<int> Fetch(uint depot,DepotManifest.ChunkData part,byte[] data,CancellationToken ct){
                Interlocked.Add(ref wire,part.UncompressedLength);return x.Fetch(depot,part,data,ct);
            }
            var completed=await new Transfer(lib,after,job,safety,Fetch,owner:Case27.Owner).RunAsync();
            long expected=0;
            foreach(var file in after.Files){
                var old=before.Files.SingleOrDefault(f=>f.Name==file.Name);
                byte[] source=old?.Chunks.SelectMany(c=>x.Data[Convert.ToHexString(c.ChunkID!)]).ToArray()??[];
                foreach(var part in file.Chunks){
                    int at=(int)part.Offset,n=(int)part.UncompressedLength;
                    if(at+n<=source.Length&&source.AsSpan(at,n).SequenceEqual(x.Data[Convert.ToHexString(part.ChunkID!)]))continue;
                    bool movable=old!=null&&Edit.Suitable(old,file)&&at+n<=source.Length&&
                        old.Chunks.Any(c=>c.ChunkID!.SequenceEqual(part.ChunkID!));
                    if(!movable)expected+=n;
                }
            }
            Assert(wire>0&&wire<after.Logical&&wire==expected,$"only missing and changed bytes fetched, expected {expected} and got {wire}");
            Assert(Identity(output)==id,"same data file, no second full copy");
            Handover.Publish(lib,after,Case27.Owner,completed.Receipts,job,()=>{});
            Assert(AsaInstall.Read(lib) is {Ready:true,Build:102},"new release ready on same drive");
            Assert(!Directory.Exists(lib.Parts)&&!Directory.EnumerateFiles(lib.Work,"staged-*").Any(),"retired download checkpoints");
            foreach(var f in after.Files)PatchTransaction.Verify(Path.Combine(lib.Game,f.Name),f,null,default);
            Assert(PatchLedger.Digest(x.Lib.Acf)==x.Acf,"unrelated client preserved");
            Console.WriteLine($"Migrated completed download. WOF {compressed}, reused {after.Logical-wire} / {after.Logical} bytes");
        }
        foreach(bool shrink in new[]{false,true}){
            using var x=new Case27(root,wide:true);
            var lib=new Library(Path.Combine(x.Lib.Root,"stopped"),AsaInstall.Id);
            Directory.CreateDirectory(lib.Apps);
            var safety=new Safety(32L<<20,1);
            using(var first=new Job(_=>{})){
                int reads=0;
                Task<int> Stop(uint dep,DepotManifest.ChunkData part,byte[] target,CancellationToken ct){
                    if(Interlocked.Increment(ref reads)==(shrink?14:7))first.Cancel();
                    return x.Fetch(dep,part,target,ct);
                }
                try{await new Transfer(lib,x.Set.Before,first,safety,Stop,owner:Case27.Owner).RunAsync();throw new Exception("pause missed");}
                catch(OperationCanceledException){}
            }
            var partial=Directory.EnumerateFiles(lib.Parts,"*.part").Single();
            var original=Identity(partial);long oldLength=new FileInfo(partial).Length;
            var changed=x.Set.After.Files.Single(f=>f.Name==Case27.Pack);
            if(shrink){
                var parts=changed.Chunks[..9];
                var bytes=parts.SelectMany(c=>x.Data[Convert.ToHexString(c.ChunkID!)]).ToArray();
                changed=changed with{Length=bytes.Length,Chunks=parts,Digest=System.Security.Cryptography.SHA1.HashData(bytes)};
                Assert(oldLength>changed.Length,"shorter updated payload");
            }
            var next=Subset(x.Set.After,x.Set.After.Files.Select(f=>f.Name==Case27.Pack?changed:f).ToArray());
            using var second=new Job(_=>{});
            long read=0;
            Task<int> Get(uint dep,DepotManifest.ChunkData part,byte[] target,CancellationToken ct){
                Interlocked.Add(ref read,part.UncompressedLength);return x.Fetch(dep,part,target,ct);
            }
            await new Transfer(lib,next,second,safety,Get,owner:Case27.Owner).RunAsync();
            string final=PathRules.FileUnder(lib.Stage,Case27.Pack);
            Assert(original==Identity(final)&&read<next.Logical&&next.Logical-read>700003,"partial data moved across build boundary");
            foreach(var file in next.Files)PatchTransaction.Verify(Path.Combine(lib.Stage,file.Name),file,null,default);
            Console.WriteLine($"Migrated partial download. Shorter {shrink}, reused {next.Logical-read} bytes");
        }
        Relocate27(root);
        Console.WriteLine($"PASS {checks} interrupted installation version change checks");
        static TransferPlan Subset(TransferPlan p,Payload[] files)=>p with{Files=files,
            Depots=p.Depots.Select(d=>d with{Size=files.Where(f=>f.Depot==d.Pack.Depot).Sum(f=>f.Length)}).ToArray()};
        static Stamp Identity(string path){
            using var f=PatchStore.At(path,readOnly:true);return PatchStore.Identity(f,path);
        }
    }
}
