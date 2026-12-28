using System.IO;
using System.Security.Cryptography;
using ArkLite;
using SteamKit2;

internal static partial class Program
{
    // No network and no handover: replay verified real Steam blocks into an isolated test library.
    static async Task Replay26(string root,string steam)
    {
        var libs=SteamFiles.Libraries(steam);
        var install=AsaInstall.Find(libs)??throw new IOException("missing ASA");
        install.CheckIdle(libs);
        PathRules.RequireNtfs(root);
        Assert(libs.All(lib=>!root.StartsWith(lib.Apps,StringComparison.OrdinalIgnoreCase)),"isolated test library");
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
        var sample=all with{Files=files,Dirs=[]};
        string dir=Fixture(root);
        var local=new Library(dir,AsaInstall.Id);
        var sources=files.ToDictionary(f=>f, f=>SingleFile.OpenStable(PathRules.FileUnder(install.Root,f.Name)));
        try{
            Directory.CreateDirectory(local.Apps);
            var index=new Dictionary<DepotManifest.ChunkData,Payload>(ReferenceEqualityComparer.Instance);
            foreach(var f in files)foreach(var chunk in f.Chunks)index.Add(chunk,f);
            var policy=new Safety(64L<<20,2);
            long wire=0;
            async Task<int> Fetch(uint depot,DepotManifest.ChunkData chunk,byte[] bytes,CancellationToken cancel)
            {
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
                try{await new Transfer(local,sample,stop,policy,Early).RunAsync();throw new Exception("stop expected");}
                catch(OperationCanceledException){Console.WriteLine("stopped after "+wire+" bytes");}
            }
            long checkpoint=wire;wire=0;
            using var job=new Job(_=>{});
            var result=await new Transfer(local,sample,job,policy,Fetch).RunAsync();
            Console.WriteLine($"resumed via {wire} more bytes. complete={sample.Logical} disk={result.Outcome.Size} saved={result.Outcome.Saved}");
            Assert(wire<sample.Logical&&wire+checkpoint>=sample.Logical,"resume reused verified chunks");
            foreach(var f in files){
                var name=PathRules.FileUnder(local.Stage,f.Name);
                using var check=SingleFile.OpenStable(name);
                Assert(SHA1.HashData(check).SequenceEqual(f.Digest),"manifest hash verified");
                Assert(SHA256.HashData(checkAtStart(check)).SequenceEqual(SHA256.HashData(checkAtStart(sources[f]))),"equal to original");
                Console.WriteLine($"{Path.GetFileName(name)} logical={f.Length} actual={Storage.Allocated(name)} attr={File.GetAttributes(name)} mode={Storage.Mode(name)}");
            }
            Assert(install.Mark==AsaInstall.Read(install.Lib)!.Mark,"installation unchanged");
            Console.WriteLine("PASS "+checks+" real chunk checks");
            static FileStream checkAtStart(FileStream f){f.Position=0;return f;}
        }finally{
            foreach(var file in sources.Values)file.Dispose();
            EndFixture(root,dir);
        }
    }
}
