using SteamKit2;
namespace ArkLite.Delta;

// A small, credential-free local inventory. Steam occasionally discards its old
// depot cache. Keep the chunk coordinates of verified installations for the next
// update and a separate immutable pair for offline recovery of an interrupted one.
internal static class PatchIndex
{
    internal const int MaxSize=128<<20;
    const int Version=0x41534131;
    static readonly UTF8Encoding Encoding=new(false,true);
    static InvalidDataException Invalid()=>new(L.S("Сбой проверки списка файлов."));
    internal static string Receipt(Library lib)=>Path.Combine(lib.For(AsaInstall.Id).Work,"installed-v1.bin");
    internal static void ValidName(string name)
    {
        PathRules.CheckRelative(name);
        if(name.Contains('/')||name.Contains('~')||name.Split('\\').Any(part=>
           part.Equals("Saved",StringComparison.OrdinalIgnoreCase)||part.Equals("Mods",StringComparison.OrdinalIgnoreCase)||
           part.Equals("ModsUserData",StringComparison.OrdinalIgnoreCase)||part.Equals("steamapps",StringComparison.OrdinalIgnoreCase)))
            throw Invalid();
    }
    internal static bool Matches(TransferPlan plan,AsaInstall game)=>plan.Selection.Ascended && plan.Build==game.Build&&
        plan.Logical==game.Size && plan.Depots.Length==game.Depots.Length &&
        plan.Depots.All(p=>game.Depots.Any(d=>d.Id==p.Pack.Depot && d.Manifest==p.Gid && p.Size==d.Size && d.Dlc==p.Pack.Dlc));
    internal static bool Matches(ReleaseInfo release,AsaInstall game)=>release.App==AsaInstall.Id&&release.Build==game.Build&&
        release.Depots.Length==game.Depots.Length&&release.Depots.All(p=>game.Depots.Any(d=>d.Id==p.Pack.Depot&&
        p.Gid==d.Manifest&&p.Size==d.Size&&p.Pack.Dlc==d.Dlc));
    // The DLC products have their own release cycles. A changed public map
    // manifest can be a real update even when the client build has not moved.
    internal static bool Available(ReleaseInfo release,AsaInstall game)
    {
        if(!game.Lib.IsAsa||release.App!=AsaInstall.Id||release.Build<game.Build||release.Build==0||
           release.Depots.Length!=game.Depots.Length||release.Depots.Select(p=>p.Pack.Depot).Distinct().Count()!=game.Depots.Length||
           release.Depots.Any(p=>p.Branch!="public"||p.Gid==0||p.Size<=0||!AsaCatalog.Packs.Contains(p.Pack)||
               !game.Depots.Any(d=>d.Id==p.Pack.Depot&&d.Dlc==p.Pack.Dlc)))return false;
        if(release.Build>game.Build)return true;
        var local=game.Depots.ToDictionary(x=>x.Id);
        return release.Depots.All(p=>p.Gid==local[p.Pack.Depot].Manifest?p.Size==local[p.Pack.Depot].Size:p.Pack.Dlc!=0)&&
            release.Depots.Any(p=>p.Pack.Dlc!=0&&p.Gid!=local[p.Pack.Depot].Manifest);
    }
    internal static void Validate(TransferPlan plan)
    {
        var sel=plan.Selection;
        sel.Validate();
        if(!sel.Ascended||plan.Build==0||!sel.Items.SequenceEqual(plan.Depots.Select(d=>d.Pack))||
           plan.Files.Length is 0 or >150000||!plan.Files.Any(f=>f.Name==AsaCatalog.Exe)||
           !plan.Files.Any(f=>f.Name.StartsWith(@"ShooterGame\Content\",StringComparison.OrdinalIgnoreCase)))throw Invalid();
        var ids=plan.Depots.ToDictionary(d=>d.Pack.Depot);
        if(plan.Depots.Any(p=>p.Gid==0||p.Branch!="public"||p.Network is <0 or >16_000_000_000_000 ||
          p.Size is <=0 or >16_000_000_000_000||plan.Files.Where(f=>f.Depot==p.Pack.Depot).Sum(f=>f.Length)!=p.Size))throw Invalid();
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int count=0;
        foreach(var file in plan.Files){
            ValidName(file.Name);
            if(!ids.ContainsKey(file.Depot)||!names.Add(file.Name)||file.Digest.Length!=20||
                file.Length is <0 or >2_199_023_255_552||file.Chunks.Length>2_000_000)throw Invalid();
            long pos=0;
            foreach(var c in file.Chunks){
                if(c.ChunkID is not {Length:20}||c.Offset!=(ulong)pos||c.UncompressedLength is 0 or >Layout.MaxBlock||
                   c.CompressedLength>2*Layout.MaxBlock||++count>3_000_000)throw Invalid();
                pos+=c.UncompressedLength;
            }
            if(pos!=file.Length)throw Invalid();
        }
        foreach(var path in names)
            for(var parent=Path.GetDirectoryName(path);!string.IsNullOrEmpty(parent);parent=Path.GetDirectoryName(parent))
                if(names.Contains(parent))throw Invalid();
    }
    static void Write(Stream stream,TransferPlan plan)
    {
        Validate(plan);
        using var writer=new BinaryWriter(stream,Encoding,true);
        writer.Write(Version);writer.Write(plan.Build);writer.Write(plan.Depots.Length);
        foreach(var d in plan.Depots){
            writer.Write(d.Pack.Depot);writer.Write(d.Gid);writer.Write(d.Size);writer.Write(d.Network);
        }
        writer.Write(plan.Files.Length);
        foreach(var f in plan.Files.OrderBy(f=>f.Name,StringComparer.Ordinal)){
            writer.Write(f.Name);writer.Write(f.Depot);writer.Write(f.Length);writer.Write(f.Digest);
            writer.Write(f.Chunks.Length);
            foreach(var c in f.Chunks){
                writer.Write(c.ChunkID!);writer.Write(c.Checksum);writer.Write(c.CompressedLength);writer.Write(c.UncompressedLength);
            }
        }
    }
    internal static string Id(TransferPlan plan)
    {
        using var hash=SHA256.Create();
        using var sink=new CryptoStream(Stream.Null,hash,CryptoStreamMode.Write);
        using var data=new BufferedStream(sink,65536);
        Write(data,plan);data.Flush();
        sink.FlushFinalBlock();return Convert.ToHexString(hash.Hash!);
    }
    internal static string Save(string name,TransferPlan plan)
    {
        using var file=PatchStore.At(name,create:true);
        using var buffer=new BufferedStream(file,256<<10);
        using var hash=SHA256.Create();
        using(var stream=new CryptoStream(buffer,hash,CryptoStreamMode.Write,true)){
            using var data=new BufferedStream(stream,65536);
            Write(data,plan);data.Flush();stream.FlushFinalBlock();
        }
        buffer.Write(hash.Hash!);buffer.Flush();file.Flush(true);
        if(file.Length>MaxSize)throw Invalid();
        return Convert.ToHexString(hash.Hash!);
    }
    internal static void SaveCurrent(Library lib,TransferPlan plan)
    {
        if(!lib.IsAsa||!plan.Selection.Ascended)throw Invalid();
        string file=Receipt(lib),temp=Path.Combine(lib.Work,Guid.NewGuid().ToString("N")+".index.tmp");
        PathRules.CheckNoLinks(file);
        Save(temp,plan);
        File.Move(temp,file,true);
    }
    internal static TransferPlan Read(string name,string? expected=null)
    {
        using var stream=PatchStore.At(name,readOnly:true);
        if(stream.Length is <64 or >MaxSize)throw Invalid();
        var bytes=new byte[checked((int)stream.Length-32)];stream.ReadExactly(bytes);
        Span<byte> digest=stackalloc byte[32];stream.ReadExactly(digest);
        if(!SHA256.HashData(bytes).AsSpan().SequenceEqual(digest)||expected!=null&&Convert.ToHexString(digest)!=expected)throw Invalid();
        using var reader=new BinaryReader(new MemoryStream(bytes,false),Encoding);
        int Count(int max){
            var count=reader.ReadInt32();
            return count>=0&&count<=max?count:throw Invalid();
        }
        if(reader.ReadInt32()!=Version)throw Invalid();
        uint build=reader.ReadUInt32();
        var depots=new Published[Count(AsaCatalog.Packs.Length)];
        for(int i=0;i<depots.Length;i++){
            uint id=reader.ReadUInt32();
            var pack=AsaCatalog.Packs.FirstOrDefault(p=>p.Depot==id)??throw Invalid();
            depots[i]=new(pack,reader.ReadUInt64(),reader.ReadInt64(),reader.ReadInt64(),"public");
        }
        var files=new Payload[Count(150000)];
        int left=3_000_000;
        for(int i=0;i<files.Length;i++){
            string path=reader.ReadString();ValidName(path);
            uint depot=reader.ReadUInt32();long length=reader.ReadInt64();byte[] fileHash=reader.ReadBytes(20);
            int n=Count(Math.Min(left,2_000_000));
            if(n*32L>reader.BaseStream.Length-reader.BaseStream.Position)throw Invalid();
            left-=n;
            var chunks=new DepotManifest.ChunkData[n];ulong pos=0;
            for(int j=0;j<n;j++){
                chunks[j]=new(reader.ReadBytes(20),reader.ReadUInt32(),pos,reader.ReadUInt32(),reader.ReadUInt32());
                pos+=chunks[j].UncompressedLength;
            }
            files[i]=new(depot,path,length,fileHash,chunks);
        }
        if(reader.BaseStream.Position!=bytes.Length)throw Invalid();
        var plan=new TransferPlan(AsaCatalog.Pick(depots.Select(x=>x.Pack.Depot)),build,depots,files,[]);
        Validate(plan);return plan;
    }
    internal static TransferPlan Installed(string client,AsaInstall game,CancellationToken ct)
    {
        var receipt=Receipt(game.Lib);PathRules.CheckNoLinks(receipt);
        if(File.Exists(receipt)){
            try{var local=Read(receipt);if(Matches(local,game))return local;}
            catch(Exception ex)when(ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException){}
        }
        var selection=AsaCatalog.Pick(game.Depots.Select(d=>d.Id));selection.Validate();
        var list=new List<Entitlement>();
        foreach(var pack in selection.Items){
            ct.ThrowIfCancellationRequested();
            var d=game.Depots.Single(x=>x.Id==pack.Depot);
            string path=Path.Combine(client,"depotcache",$"{d.Id}_{d.Manifest}.manifest");
            PathRules.CheckNoLinks(path);
            if(!File.Exists(path))throw new IOException(L.S("Списки файлов Steam недоступны. Проверь установку игры в Steam."));
            using var file=SingleFile.OpenStable(path);
            if(file.Length is <32 or >(48<<20))throw Invalid();
            var manifest=DepotManifest.Deserialize(file);
            list.Add(new(new(pack,d.Manifest,d.Size,checked((long)manifest.TotalCompressedSize),"public"),manifest));
        }
        var plan=TransferPlan.BuildPlan(selection,new(game.Build,list.Select(x=>x.Source).ToArray(),AsaInstall.Id),list.ToArray());
        Validate(plan);
        if(!Matches(plan,game))throw Invalid();
        return plan;
    }
}
