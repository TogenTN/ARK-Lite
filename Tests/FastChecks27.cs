using ArkLite;
using ArkLite.Delta;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using SteamKit2;
using SteamKit2.Internal;
using ProtoBuf;

internal static partial class Program
{
    static void FastChecks27(string root)
    {
        var posts=new Queue<Action>();var meters=new List<Meter>();
        var display=new MeterDisplay(posts.Enqueue,meters.Add);
        using(var busy=new Job(display.Post)){
            for(int i=0;i<10_000;i++)busy.Report(new("burst","file",i,10_000),true);
            Assert(posts.Count==1&&meters.Count==0,"one pending display update");
            posts.Dequeue()();
            Assert(meters.Single().Done==9999,"latest display update wins");
            busy.Report(new("space","",MissingDisk:8311),true);
            busy.Report(new("late","",91,100),true);
            posts.Dequeue()();
            Assert(meters.Last().MissingDisk==8311&&busy.IsPaused,"space warning survives late progress");
            busy.Pause(false);
            busy.Report(new("resumed","",100,100),true);posts.Dequeue()();
            Assert(posts.Count==0&&meters.Last().Done==100,"display resumes");
        }
        var names=new[]{"steam.exe","ShooterGame.exe","ShooterGame_BE.exe","ShooterGameServer.exe","ArkAscended.exe","ArkAscended_BE.exe","ArkAscendedServer.exe","ArkAscendedServer_BE.exe"};
        foreach(string image in names){
            var found=default(GameActivity).Include(image.ToUpperInvariant());
            Assert(found.Steam==(image=="steam.exe")&&found.Ascended==image.StartsWith("Ark")&&found.Evolved==image.StartsWith("Shooter"),"recognize only exact process names");
            Assert(found==default(GameActivity).Include(image.AsSpan()[..^4])&&default(GameActivity).Include(image+".tmp")==default,"extension and exact matching");
        }
        Assert(GameActivity.TryRead(out _),"supported Windows process snapshot");
        foreach(var path in new[]{@"b\COM1.txt",@"dir/../unsafe","X:/file","part/","/file","a//b","PRN .data","aux","folder/COM²",".", "..","nul.foo","Lpt4","COM8.abc","ConOut$","a\0b","a|b","a:b","a. ","b\\","b.\\c",new string('a',256)})
            Rejected(()=>PathRules.CheckRelative(path),"unsafe path components");
        foreach(var path in new[]{@"a\map.uasset","файл/地图.umap","a/b/c","test..txt","COM22",".mod","a.b/c","LPT_view","Папка/Карты","COM²0.sav",new string('x',255)})PathRules.CheckRelative(path);
        string fixture=Fixture(root);
        try{
            JournalChecks27(fixture);
            ManifestChecks27(fixture);
            MixedInventory27(fixture);
        }finally{EndFixture(root,fixture);}
        ParallelAudit27(root);
        QuoteChecks27(root);
        ParallelCommit27(root);
        VerifyDownload27(root).GetAwaiter().GetResult();
        Console.WriteLine($"PASS {checks} fast scan, manifest, ledger, path and inventory checks");
    }
    static void JournalChecks27(string fixture)
    {
        string path=Path.Combine(fixture,"ledger.tsv");
        var sb=new StringBuilder();
        var expected=new Dictionary<string,Claim>(StringComparer.OrdinalIgnoreCase);
        var notes=new Dictionary<string,Claim>(StringComparer.OrdinalIgnoreCase);
        for(int i=0;i<12500;i++){
            string key=@"каталог\例"+(i%1423).ToString("D5")+".umap";
            if(i%7==0)key=key.ToUpperInvariant();
            var mode=(PackMode)(i%4);
            var id=new FileIdentity(123,(ulong)i,1,1000+i,5000+i).Stamp;
            notes.Remove(key);
            if(i%5==0){
                expected.Remove(key);
                if(i%10==0){sb.Append($"-\t{(uint)mode}!{id}\t{key}");notes[key]=new(id,mode);}
                else sb.Append($"-\t{id}\t{key}");
            }else{expected[key]=new(id,mode);sb.Append($"{(uint)mode}\t{id}\t{key}");}
            sb.Append((i%3) switch{0=>"\r\n",1=>"\n",_=>"\r"});
        }
        sb.Append("too\tmany\tfields\tx\n0\t"+new string('q',140000)+"\toversize\n0\tid\tlast");
        expected["last"]=new("id",PackMode.Fast);
        File.WriteAllText(path,sb.ToString(),new UTF8Encoding(true));
        var other=new Dictionary<string,Claim>(StringComparer.OrdinalIgnoreCase);
        var actual=Journal.ReadPath(path,other);
        Assert(actual.Count==expected.Count&&expected.All(e=>actual[e.Key]==e.Value),"chunk boundaries, unicode, rewrites, oversized rows and unclosed EOF");
        Assert(notes.Count==other.Count&&notes.All(e=>other[e.Key]==e.Value),"no-savings and manual restore");
    }
    static void ManifestChecks27(string root)
    {
        var lib=new Library(root,AsaInstall.Id);
        var depot=new AsaDepot(AsaInstall.Base,33,40000,0);
        var game=new AsaInstall(lib,4,4,40000,0,0,0,[depot],0,true);
        string cache=Directory.CreateDirectory(Path.Combine(root,"depotcache")).FullName;
        string path=Path.Combine(cache,$"{depot.Id}_33.manifest");
        const string name="pakchunk0-Windows.pak";
        static byte[] Manifest(byte value,ulong gid=33,bool encrypted=false,string file=name,bool duplicate=false)
        {
            var row=new ContentManifestPayload.FileMapping{
                filename=Path.Combine(AsaInstall.Packages,file),size=40000,sha_content=Enumerable.Repeat(value,20).ToArray(),sha_filename=new byte[20]};
            row.chunks.Add(new(){sha=new byte[20],cb_original=40000,cb_compressed=32000});
            var body=new ContentManifestPayload();body.mappings.Add(row);
            if(duplicate)body.mappings.Add(row);
            var info=new ContentManifestMetadata{depot_id=AsaInstall.Base,gid_manifest=gid,creation_time=(uint)(500+gid),
                filenames_encrypted=encrypted,cb_disk_original=40000,cb_disk_compressed=32000,unique_chunks=1};
            using var data=new MemoryStream();
            using var writer=new BinaryWriter(data,Encoding.UTF8,true);
            void Section<T>(uint magic,T message){
                using var ms=new MemoryStream();Serializer.Serialize(ms,message);
                writer.Write(magic);writer.Write((int)ms.Length);writer.Write(ms.ToArray());
            }
            Section(0x71F617D0,body);Section(0x1F4812BE,info);Section(0x1B81B817,new ContentManifestSignature{signature=new byte[16]});
            writer.Write(0x32C415ABu);writer.Flush();return data.ToArray();
        }
        var raw=Manifest(11);
        File.WriteAllBytes(path,raw);
        var timestamp=File.GetLastWriteTimeUtc(path);
        var full=DepotManifest.Deserialize(raw);
        var compact=AsaManifestView.Read(new MemoryStream(raw),default)!;
        Assert(compact.Files.Count==1&&compact.Depot==full.DepotID&&compact.Manifest==full.ManifestGID&&compact.Created==full.CreationTime&&
            compact.Files[0].FileName==full.Files![0].FileName&&compact.Files[0].FileHash!.SequenceEqual(full.Files![0].FileHash),"same catalog as SteamKit");
        AsaReport Read()=>AsaCompare.Scan(game,root,default);
        var first=Read().Packages.Single();
        first.Hash[0]=99;
        Assert(Read().Packages.Single().Hash[0]==11,"caller cannot poison cached digest");
        File.WriteAllBytes(path,Manifest(12));File.SetLastWriteTimeUtc(path,timestamp);
        Assert(new FileInfo(path).Length==raw.Length&&Read().Packages.Single().Hash[0]==12,"replacement with identical name, time and size invalidates cache");
        string old=Path.Combine(cache,$"{depot.Id}_32.manifest");
        File.WriteAllBytes(old,Manifest(11,32));File.SetLastWriteTimeUtc(old,timestamp.AddMinutes(-10));
        Assert(Read().Changed==40000,"historical comparison");
        File.WriteAllBytes(old,Manifest(12,32));File.SetLastWriteTimeUtc(old,timestamp.AddMinutes(-10));
        Assert(Read().Changed==0,"changing historical manifest invalidates history");
        var oversized=raw.ToArray();BitConverter.GetBytes(int.MaxValue).CopyTo(oversized,4);
        foreach(var bad in new[]{Manifest(1,11),Manifest(9,encrypted:true),Manifest(1,file:"../escape"),Manifest(1,duplicate:true),
            raw[..^1],raw[..^12],oversized,raw.Concat(new byte[]{1}).ToArray()}){
            File.WriteAllBytes(path,bad);
            Assert(Read().Packages.Length==0,"reject untrusted or incomplete catalogs");
        }
        File.WriteAllBytes(path,raw);
        using(var locked=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.None))
            Assert(Read().Packages.Length==0,"cached data never bypasses file access checks");
        File.Delete(path);
        Assert(Read().Packages.Length==0,"deleted catalog not reused");
    }
    static void MixedInventory27(string fixture)
    {
        var lib=new Library(fixture);
        string content=Directory.CreateDirectory(Path.Combine(lib.Game,@"ShooterGame\Content\Bench")).FullName;
        string executable=Path.Combine(lib.Game,Catalog.Exe);
        Directory.CreateDirectory(Path.GetDirectoryName(executable)!);File.WriteAllText(executable,"fixture");
        File.WriteAllText(lib.Acf,"\"AppState\" { \"appid\" \"346110\" \"installdir\" \"ARK\" \"StateFlags\" \"4\" \"buildid\" \"12345\" \"SizeOnDisk\" \"200000000\" \"InstalledDepots\" { \"346111\" { \"manifest\" \"1\" } } }");
        var app=Installed.Read(lib)!;
        var data=new byte[128*1024];
        new Random(203).NextBytes(data.AsSpan(0,8192));
        int cluster=Storage.Cluster(lib.Game);
        var relative=new List<string>();long disk=0,plain=0;
        string Item(int i)=>Path.Combine(content,$"entry-{i:D4}.uasset");
        using(var journal=new Journal(lib)){
            for(int i=0;i<1050;i++){
                string path=Item(i);
                string name=Path.GetRelativePath(lib.Game,path);relative.Add(name);
                File.WriteAllBytes(path,data);
                if(i%100==0){
                    var result=SingleFile.Apply(path,name,(PackMode)((i/100)%4),false,journal,null,Safety.Standard,cluster,default);
                    Assert(result.Changed&&result.Saved>0,"WOF transform");
                }
                using var f=SingleFile.OpenStable(path,out var stamp);
                if(i%2==0&&i%100!=0)journal.NoSavings(name,stamp,PackMode.Fast);
                var allocated=Storage.Allocated(path);
                Assert(Storage.Mode(f.SafeFileHandle,path)==Storage.Mode(path)&&Storage.Allocated(f.SafeFileHandle,path)==allocated,"handle queries equal path queries");
                disk+=Storage.Round(allocated,cluster);plain+=Storage.Round(stamp.Size,cluster);
            }
        }
        using var job=new Job(_=>{});
        var a=Maintenance.Analyze(app,job);var b=Maintenance.Analyze(app,job,true);
        Assert(a.Files.SequenceEqual(b.Files)&&a.Files.Select(f=>f.Relative).SequenceEqual(relative)&&a.Inaccessible==0&&a.Owned==11&&a.NoSavings.Count==514,"mixed batches preserve order across 512 entries");
        Assert(a.Saved==plain-disk&&a.PackedSaved==a.RestoreNeed&&a.Owned==b.Owned,"fast totals");
        foreach(var mode in Enum.GetValues<PackMode>()){
            var done=a.Files.Where(f=>a.Handled(f,mode)).ToArray();
            var scope=CompressionScope.Create(a,false,mode);
            Assert(a.Processed(mode)==done.Sum(f=>f.Length)&&a.HandledCount(mode)==done.Length&&
                scope.Before==done.Length&&scope.Total==a.Files.Sum(f=>f.Length)&&a.Processed(mode)+a.Remaining(mode)==scope.Total,"same totals for each mode");
        }
        using(var held=new FileStream(Item(12),FileMode.Open,FileAccess.Read,FileShare.None)){
            var denied=Maintenance.Analyze(app,job);
            Assert(denied.Inaccessible==1&&denied.Files.Select(f=>f.Relative).SequenceEqual(relative.Where((_,i)=>i!=12)),"locked slot removed in order");
        }
        var auto=SpaceReport.Read(lib.Game,job);var quiet=SpaceReport.Read(lib.Game,job,true);
        Assert(auto.Files==1051&&auto.Skipped==0&&auto.Saved==a.Saved&&auto.Groups.SequenceEqual(quiet.Groups)&&auto.OnDisk==quiet.OnDisk,"matching all-folder inventory");
    }
    static void ParallelCommit27(string root)
    {
        using var x=new Case27(root,wide:true);
        // Values recorded with the previous writer. Old journals and index files
        // must still be accepted after optimizing their serialization.
        Assert(PatchIndex.Id(x.Set.Before)=="6B9196BB73A167941E5DBE636ABB1774E8A7E5D13D8054FBBB54EDEDAC036347"&&
               PatchIndex.Id(x.Set.After)=="E264738A3DA9514B236BFFCBE5EE748E6F90C9810EF710EE74463B416CC794EA","Beta 2 index identities");
        Assert(Convert.ToHexString(x.Set.Changes.Single(e=>e.Name==Case27.Pack).Delta!.Seal)=="0D4590B6C1C00A1C92D9D6222AED968F3AED7B361D799AB62BD62023A34E740C"&&
               Convert.ToHexString(x.Set.Changes.Single(e=>e.Name==Case27.Map).Delta!.Seal)=="55FC09D5F933088228A511EE69BE2A5EBFF9129B4AC0EC66D1EE0D576E834424","Beta 2 recovery layout identities");
        var progress=new List<long>();
        using var job=new Job(m=>progress.Add(m.Done));
        string unchanged=x.Set.Before.Files.Single(f=>f.Name.EndsWith("Shared.bin",StringComparison.Ordinal)).Name;
        string path=x.FileName(unchanged);
        byte[] bytes=File.ReadAllBytes(path);
        using(var book=x.Begin()){
            File.WriteAllBytes(path,new byte[bytes.Length]);
            var action=new PatchTransaction(book,job,()=>{});
            Rejected(()=>action.Forward(x.Set.After,Case27.Owner,x.Fetch,()=>throw new Exception("published corruption"),3),"corrupt unchanged package");
            Assert(action.LastFile==unchanged&&PatchLedger.Digest(x.Lib.Acf)==x.Acf,"old build retained on failed final check");
        }
        File.WriteAllBytes(path,bytes);
        progress.Clear();
        bool published=false;
        using(var book=PatchLedger.Open(x.Lib)){
            var resume=new PatchTransaction(book,job,()=>{});
            resume.Forward(x.Set.After,Case27.Owner,x.Fetch,()=>{
                foreach(var f in x.Set.After.Files)
                    Rejected(()=>{using var output=File.Open(x.FileName(f.Name),FileMode.Open,FileAccess.Write,FileShare.Read);},"locked through publication");
                published=true;
            },3);
        }
        Assert(published&&progress.Count>0&&progress.SequenceEqual(progress.Order())&&progress[^1]==4*x.Set.Units+x.Set.After.Logical,"resumed verification totals");
        x.Check(true);
    }
    static void ParallelAudit27(string root)
    {
        using var fixture=new Case27(root,wide:true);
        var game=AsaInstall.Read(fixture.Lib)!;
        var plan=fixture.Set.Before;
        var progress=new List<long>();
        using var job=new Job(m=>progress.Add(m.Done));
        var sequential=AsaAudit.Check(game,plan,job,quiet:true);
        progress.Clear();
        var simultaneous=AsaAudit.Check(game,plan,job);
        Assert(sequential.Bytes==simultaneous.Bytes&&simultaneous.Bytes==plan.Logical&&simultaneous.Checked==plan.Files.Length&&
            simultaneous.Failed.Length==0&&progress.SequenceEqual(progress.Order())&&progress.Last()==plan.Logical,"ordered and complete audit");
        foreach(string name in new[]{Case27.Map,Case27.Pack}){
            using var output=new FileStream(fixture.FileName(name),FileMode.Open,FileAccess.ReadWrite,FileShare.None);
            int value=output.ReadByte();output.Position=0;output.WriteByte((byte)(value^1));
        }
        var errors=AsaAudit.Check(game,plan,job);
        Assert(errors.Failed.SequenceEqual([Case27.Pack,Case27.Map]),"corrupt files reported in manifest order");
        using var cancel=new Job(_=>{});cancel.Pause(true);
        var pending=Task.Run(()=>AsaAudit.Check(game,plan,cancel));
        cancel.Cancel();
        try{pending.GetAwaiter().GetResult();throw new Exception("ignored cancellation");}catch(OperationCanceledException){}
    }
}
