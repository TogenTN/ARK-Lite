using SteamKit2;

namespace ArkLite;

// Compare two local Steam downloads. A path inside a depot is only ever a key, never a disk path.
internal static class AsaCompare
{
    sealed record Entry(long Size,byte[] Hash);
    sealed record Index(DateTime Created,Dictionary<string,Entry> Entries);
    // Only the read-only file catalog is shared. Patch and transfer plans
    // continue to load all chunk coordinates and validate them independently.
    // A filename and a timestamp alone cannot detect an in-place replacement.
    readonly record struct CatalogKey(uint Id,ulong Gid,string Digest);
    const int MaxIndexes=48, MaxCatalogCost=12<<20;
    static readonly object gate=new();
    static readonly Dictionary<CatalogKey,Index> indexes=[];
    static readonly Queue<(CatalogKey Key,long Cost)> order=[];
    static long cost;
    static Index Remember(CatalogKey key,Index index,long size)
    {
        if(size>MaxCatalogCost)return index;
        lock(gate){
            if(indexes.TryGetValue(key,out var found))return found;
            while((indexes.Count>=MaxIndexes||cost+size>MaxCatalogCost)&&order.TryDequeue(out var old)){
                indexes.Remove(old.Key);cost-=old.Cost;
            }
            indexes.Add(key,index);
            order.Enqueue((key,size));cost+=size;
            return index;
        }
    }
    internal sealed record Cached(uint Id,ulong Gid,string Path,DateTime When);
    const int MaxManifest=48*1024*1024;
    internal static Cached[] Locate(string? client,AsaInstall game,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(client))return [];
        var root=Path.Combine(client,"depotcache");
        var files=new List<Cached>();
        var depots=game.Depots.Select(d=>d.Id).ToHashSet();
        try{
            if(!Directory.Exists(root))return [];
            PathRules.CheckNoLinks(root);
            foreach(var file in new DirectoryInfo(root).EnumerateFiles("*.manifest").Take(20000)){
                ct.ThrowIfCancellationRequested();
                string[] fields=Path.GetFileNameWithoutExtension(file.Name).Split('_');
                if(fields.Length!=2||!uint.TryParse(fields[0],out uint id)||!depots.Contains(id)
                    ||!ulong.TryParse(fields[1],out ulong gid)||gid==0||file.Name!=$"{id}_{gid}.manifest"
                    ||(file.Attributes&FileAttributes.ReparsePoint)!=0||file.Length is <32 or >MaxManifest)continue;
                files.Add(new(id,gid,file.FullName,file.LastWriteTimeUtc));
            }
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException){return [];}
        return files.ToArray();
    }
    static Index? Read(Cached? file,CancellationToken ct)
    {
        if(file==null)return null;
        try{
            ct.ThrowIfCancellationRequested();
            using var stream=SingleFile.OpenStable(file.Path);
            if(stream.Length is <32 or >MaxManifest)return null;
            var fingerprint=new CatalogKey(file.Id,file.Gid,Convert.ToHexString(Hashing.Hash(stream,HashAlgorithmName.SHA256,ct)));
            ct.ThrowIfCancellationRequested();
            lock(gate)if(indexes.TryGetValue(fingerprint,out var index))return index;
            stream.Position=0;
            var meta=AsaManifestView.Read(stream,ct);
            if(meta==null||meta.Depot!=file.Id||meta.Manifest!=file.Gid)return null;
            var rows=new Dictionary<string,Entry>(StringComparer.OrdinalIgnoreCase);
            long size=256;
            foreach(var item in meta.Files){
                ct.ThrowIfCancellationRequested();
                if(item.Flags.HasFlag(EDepotFileFlag.Directory))continue;
                if(item.Flags.HasFlag(EDepotFileFlag.Symlink)||!string.IsNullOrEmpty(item.LinkTarget)||item.FileHash is not {Length:20}
                    ||item.TotalSize>16_000_000_000_000L)return null;
                string key=item.FileName.Replace('/','\\');
                PathRules.CheckRelative(key);
                if(!rows.TryAdd(key,new((long)item.TotalSize,item.FileHash)))return null;
                size+=224+2*key.Length;
            }
            return Remember(fingerprint,new(meta.Created,rows),size);
        }catch(Exception e)when(e is not OperationCanceledException and not OutOfMemoryException){return null;}
    }
    internal static AsaReport Scan(AsaInstall game,string? client,CancellationToken ct,Action<int,int>? progress=null)
    {
        ct.ThrowIfCancellationRequested();
        var cache=Locate(client,game,ct);
        var active=game.Depots.FirstOrDefault(d=>d.Id==AsaInstall.Base);
        var now=cache.FirstOrDefault(x=>x.Id==AsaInstall.Base&&x.Gid==active?.Manifest);
        var last=cache.Where(x=>x.Id==AsaInstall.Base&&x.When<now?.When&&x.Gid!=active?.Manifest).MaxBy(x=>x.When);
        var packages=new List<AsaPackage>();
        var parts=new List<AsaPart>();
        static bool Close(Cached? p,Cached? q)=>p!=null&&q!=null&&(p.When-q.When).Duration()<=TimeSpan.FromMinutes(5);
        foreach(var depot in game.Depots.OrderBy(d=>d.Id)){
            ct.ThrowIfCancellationRequested();
            progress?.Invoke(parts.Count,game.Depots.Length);
            var live=cache.FirstOrDefault(x=>x.Id==depot.Id&&x.Gid==depot.Manifest);
            var current=Read(live,ct);
            if(current!=null&&current.Entries.Values.Sum(x=>x.Size)!=depot.Size)current=null;
            var old=live==null?null:cache.Where(x=>x.Id==depot.Id&&x.When<live.When&&x.Gid!=live.Gid)
                .MaxBy(x=>x.When);
            var previous=current!=null&&Close(live,now)&&Close(old,last)?Read(old,ct):null;
            int count=0;long? delta=null;
            if(current!=null){
                foreach(var (path,entry) in current.Entries){
                    if(string.Equals(Path.GetDirectoryName(path),AsaInstall.Packages,StringComparison.OrdinalIgnoreCase))
                        packages.Add(new(Path.GetFileName(path),entry.Size,entry.Hash.ToArray(),depot.Id));
                }
                if(previous!=null&&previous.Created<current.Created){
                    delta=0;
                    foreach(var (path,entry) in current.Entries){
                        if(previous.Entries.TryGetValue(path,out var before)&&before.Size==entry.Size&&before.Hash.AsSpan().SequenceEqual(entry.Hash))continue;
                        count++;delta+=entry.Size;
                    }
                }
            }
            parts.Add(new(depot,delta,count));
        }
        progress?.Invoke(parts.Count,game.Depots.Length);
        var found=packages.Select(x=>x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var p in AsaReceipt.Read(game))if(!found.Contains(p.Name))packages.Add(p);
        // Conflicting entries are excluded from the transform allowlist.
        return new(game,parts.ToArray(),packages.GroupBy(x=>x.Name,StringComparer.OrdinalIgnoreCase)
            .Where(group=>group.Count()==1).Select(group=>group.First()).ToArray());
    }
}
