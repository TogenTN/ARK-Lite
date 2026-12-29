namespace ArkLite;

// Local receipt for a fresh download. Steam may not have populated its depot cache yet.
// Only pack names, sizes, hashes and version IDs are saved. No user ID or authentication data.
internal sealed record AsaReceipt(uint Build,string ManifestIds,AsaPackage[] Packages)
{
    static string FileName(string apps)=>Path.Combine(apps,"ArkLite-2399830","verified-packs-v1.json");
    static string Index(IEnumerable<(uint Id,ulong Manifest)> items)=>string.Join(',',items.OrderBy(x=>x.Id).Select(x=>$"{x.Id}/{x.Manifest}"));
    internal static void Save(Library lib,TransferPlan plan)
    {
        if(!plan.Selection.Ascended||!lib.IsAsa)throw new InvalidDataException();
        var list=plan.Files.Where(f=>AsaWrite.Asset(f.Name,f.Length)).Select(f=>new AsaPackage(Path.GetFileName(f.Name),f.Length,f.Digest,f.Depot)).ToArray();
        if(list.Length>2048)return;
        var state=new AsaReceipt(plan.Build,Index(plan.Depots.Select(d=>(d.Pack.Depot,d.Gid))),list);
        string path=FileName(lib.Apps);
        PathRules.CheckNoLinks(path);
        string temp=Path.Combine(lib.Work,Guid.NewGuid().ToString("N")+".tmp");
        using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            Storage.EnsureLocation(file.SafeFileHandle,temp);
            JsonSerializer.Serialize(file,state);file.Flush(true);
        }
        File.Move(temp,path,true);
    }
    internal static AsaPackage[] Read(AsaInstall game)
    {
        var path=FileName(game.Lib.Apps);
        try{
            PathRules.CheckNoLinks(path);
            if(!File.Exists(path))return [];
            using var stream=SingleFile.OpenStable(path);
            if(stream.Length>1024*1024)return [];
            var receipt=JsonSerializer.Deserialize<AsaReceipt>(stream);
            if(receipt==null||receipt.Build!=game.Build||receipt.ManifestIds!=Index(game.Depots.Select(x=>(x.Id,x.Manifest)))
                ||receipt.Packages is not {Length:>0 and <=2048})return [];
            if(receipt.Packages.Any(p=>p==null||string.IsNullOrEmpty(p.Name)||p.Name.Length>100||p.Name!=Path.GetFileName(p.Name)
                ||p.Hash is not {Length:20}||!AsaWrite.Asset(Path.Combine(AsaInstall.Packages,p.Name),p.Length)))return [];
            return receipt.Packages;
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or JsonException or ArgumentException or Win32Exception){return [];}
    }
}
