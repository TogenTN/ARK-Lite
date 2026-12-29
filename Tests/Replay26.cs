using System.IO;
using System.Security.Cryptography;
using ArkLite;
using SteamKit2;

internal static partial class Program
{
    // Replay verified Steam blocks into a separate test library. Only the detached
    // library receives a fixture ACF. No Steam connection or runnable game is needed.
    static async Task Replay26(string root,string steam)
    {
        var libs=SteamFiles.Libraries(steam);
        var install=AsaInstall.Find(libs)??throw new IOException("missing ASA");
        install.CheckIdle(libs);
        PathRules.RequireNtfs(root);
        PathRules.CheckNoLinks(root);
        Assert(!root.StartsWith(@"C:\",StringComparison.OrdinalIgnoreCase)&&
            libs.All(lib=>!root.StartsWith(lib.Root,StringComparison.OrdinalIgnoreCase)),"isolated test library");
        var selection=AsaCatalog.Pick([AsaInstall.Base,3059650]);
        var owned=selection.Items.Select(p=>{
            var dep=install.Depots.Single(d=>d.Id==p.Depot);
            using var input=SingleFile.OpenStable(Path.Combine(steam,"depotcache",$"{dep.Id}_{dep.Manifest}.manifest"));
            var m=DepotManifest.Deserialize(input);
            return new Entitlement(new(p,dep.Manifest,dep.Size,(long)m.TotalCompressedSize,"public"),m);
        }).ToArray();
        var all=TransferPlan.BuildPlan(selection,new(install.Build,owned.Select(p=>p.Source).ToArray(),AsaInstall.Id),owned);
        var files=all.Files.Where(f=>AsaWrite.Asset(f.Name,f.Length)&&
            (AsaWrite.Large(f.Name,f.Length)&&f.Length<7_000_000_000L||f.Length is >40_000_000 and <2_000_000_000)).ToArray();
        Assert(files.Length>2&&files.Any(x=>AsaWrite.Large(x.Name,x.Length)),"real samples");
        Storage.RequireSpace(root,files.Sum(x=>x.Length)*2);
        byte[] placeholder="Non-executable install fixture"u8.ToArray();
        var stub=new Payload(AsaInstall.Base,AsaCatalog.Exe,placeholder.LongLength,SHA1.HashData(placeholder),
            [new(SHA1.HashData(placeholder),0,0,(uint)placeholder.Length,(uint)placeholder.Length)]);
        var payloads=files.Append(stub).ToArray();
        var sample=new TransferPlan(selection,301,selection.Items.Select((p,i)=>new Published(p,(ulong)(301+i),
            payloads.Where(f=>f.Depot==p.Depot).Sum(f=>f.Length),123,"public")).ToArray(),payloads,[]);
        string dir=Fixture(root);
        var local=new Library(dir,AsaInstall.Id);
        var sources=new Dictionary<Payload,FileStream>();
        try{
            foreach(var f in files){
                string path=PathRules.FileUnder(install.Root,f.Name);
                PathRules.CheckNoLinks(path);
                var source=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,1,FileOptions.Asynchronous|FileOptions.RandomAccess);
                sources.Add(f,source);
                Storage.EnsureLocation(source.SafeFileHandle,path);
            }
            Directory.CreateDirectory(local.Apps);
            var index=new Dictionary<DepotManifest.ChunkData,Payload>(ReferenceEqualityComparer.Instance);
            foreach(var f in files)foreach(var chunk in f.Chunks)index.Add(chunk,f);
            var policy=new Safety(64L<<20,2);
            long wire=0;
            async Task<int> Fetch(uint depot,DepotManifest.ChunkData chunk,byte[] bytes,CancellationToken cancel)
            {
                if(ReferenceEquals(stub.Chunks[0],chunk)){
                    placeholder.CopyTo(bytes,0);Interlocked.Add(ref wire,placeholder.Length);return placeholder.Length;
                }
                var f=index[chunk];
                if(f.Depot!=depot)throw new InvalidDataException();
                int n=await RandomAccess.ReadAsync(sources[f].SafeFileHandle,bytes.AsMemory(0,(int)chunk.UncompressedLength),(long)chunk.Offset,cancel);
                Interlocked.Add(ref wire,n);return n;
            }
            using(var stop=new Job(_=>{})){
                async Task<int> Early(uint id,DepotManifest.ChunkData chunk,byte[] bytes,CancellationToken ct){
                    if(Interlocked.Read(ref wire)>190L<<20)stop.Cancel();
                    return await Fetch(id,chunk,bytes,ct);
                }
                try{await new Transfer(local,sample,stop,policy,Early,owner:123).RunAsync();throw new Exception("stop expected");}
                catch(OperationCanceledException){Console.WriteLine("stopped after "+wire+" bytes");}
            }
            long checkpoint=wire;wire=0;
            using var job=new Job(_=>{});
            var result=await new Transfer(local,sample,job,policy,Fetch,owner:123).RunAsync();
            Console.WriteLine($"resumed via {wire} more bytes. complete={sample.Logical} disk={result.Outcome.Size} saved={result.Outcome.Saved}");
            Assert(wire<sample.Logical&&wire+checkpoint>=sample.Logical,"resume reused verified chunks");
            var redo=await new Transfer(local,sample,job,policy,(_,_,_,_)=>throw new Exception("repeated download"),owner:123).RunAsync();
            Assert(redo.Outcome.Saved==result.Outcome.Saved,"repeat verification does not repack");
            try{
                Handover.Publish(local,sample,123,redo.Receipts,job,()=>install.CheckIdle(libs),()=>throw new Interrupted27());
                throw new Exception("missed installation cut");
            }catch(Interrupted27){}
            Assert(AsaDelivery.Pending(local)&&!File.Exists(local.Acf),"registration left incomplete in the mirror");
            AsaDelivery.Resume(local,job,()=>install.CheckIdle(libs));
            var app=AsaInstall.Read(local)!;
            Assert(app.Ready&&app.Depots.Length==2&&app.Depots.Any(d=>d.Id==3059650)&&
                ArkLite.Delta.PatchIndex.Matches(ArkLite.Delta.PatchIndex.Installed(dir,app,default),app),"installed fixture contains base and selected map");
            foreach(var f in files){
                var name=PathRules.FileUnder(local.Game,f.Name);
                using var check=SingleFile.OpenStable(name);
                Assert(ArkLite.Delta.Bytes.Check(check,f.Length,HashAlgorithmName.SHA1)==Convert.ToHexString(f.Digest),"manifest hash verified");
                Assert(ArkLite.Delta.Bytes.Check(check,f.Length,HashAlgorithmName.SHA256)==
                    ArkLite.Delta.Bytes.Check(sources[f],f.Length,HashAlgorithmName.SHA256),"equal to original");
                Console.WriteLine($"{Path.GetFileName(name)} logical={f.Length} actual={Storage.Allocated(name)} attr={File.GetAttributes(name)} mode={Storage.Mode(name)}");
            }
            Assert(install.Mark==AsaInstall.Read(install.Lib)!.Mark,"installation unchanged");
            Console.WriteLine("PASS "+checks+" real chunk checks");
        }finally{
            foreach(var file in sources.Values)file.Dispose();
            EndFixture(root,dir);
        }
    }
}
