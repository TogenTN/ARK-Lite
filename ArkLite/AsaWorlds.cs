using System.Buffers;
using ArkLite.Delta;
namespace ArkLite;

// Copies live inside the selected Steam library, outside both games and the
// dedicated server. Only fixed save roots can be restored, never Config or Mods.
internal sealed record AsaArea(Library Lib,bool Server,string Folder)
{
    internal string Root=>Server?Path.Combine(Lib.Apps,"common",AsaServer.Folder):Lib.Game;
    internal string Source=>Path.Combine(GameSettings.Saved(Root),Folder);
    internal string Store=>Path.Combine(Lib.Apps,Server?"ArkLite-2430930":"ArkLite-2399830","Worlds");
    internal string Title=>Folder switch{
        "SavedArksLocal"=>L.S("Одиночные миры"),"SavedArks"=>L.S("Миры сервера"),
        "LocalProfiles"=>L.S("Профили игроков"),"SaveGames"=>L.S("Данные игрока"),"DinoExports"=>L.S("Экспорт динозавров"),
        _=>throw new InvalidDataException()
    };
    internal void Validate()
    {
        if(!Lib.IsAsa||(Server?Folder!="SavedArks":!AsaWorlds.Solo.Contains(Folder)))throw AsaWorlds.Invalid();
        PathRules.RequireNtfs(Root);PathRules.CheckNoLinks(Source);PathRules.CheckNoLinks(Store);
        if(!Directory.Exists(Root))throw AsaWorlds.Invalid();
    }
}
internal sealed record AsaWorldMeta(int Format,bool Server,string Folder,long Time,SavedItem[] Files);
internal sealed record AsaCopy(AsaArea Area,Guid Id,long Time,long Size,int Count)
{
    internal string DirectoryName=>Path.Combine(Area.Store,Id.ToString("N"));
    internal string Content=>Path.Combine(DirectoryName,"data");
}
internal sealed record AsaLive(AsaArea Area,long Bytes,int Count,long Time);
internal sealed record AsaShelf(AsaLive[] Live,AsaCopy[] Copies,int Invalid);
internal sealed record PendingWorld(AsaArea Area,Guid Previous,Guid Selected)
{
    internal string Work=>Path.Combine(Area.Store,$"restore-{Area.Folder}-{Previous:N}-{Selected:N}");
    internal string Fresh=>Path.Combine(Work,"data");
    internal AsaCopy Original=>new(Area,Previous,0,0,0);
}

internal static class AsaWorlds
{
    internal static readonly string[] Solo=["SavedArksLocal","LocalProfiles","SaveGames","DinoExports"];
    const int MaxCount=30000,MaxIndex=16<<20;
    static readonly string[] Known=[".ark",".arkprofile",".arktribe",".profilebak",".tribebak",".arkbak",".arkprofilebak",".arktribebak",
        ".arktributetribe",".playerdata",".arkdino",".arkcluster",".arkcharactersetting",".tmpcharactersetting",".formertribeownerlog",
        ".arkrbf",".arkprofiletemp",".arktribetemp",".bak",".sav",".tmp",".arktemp"];
    internal static InvalidDataException Invalid()=>new(L.S("Проверь папку сохранений. Копия повреждена или содержит неподдерживаемые файлы."));
    static void Allowed(AsaArea area,string name)
    {
        if(string.IsNullOrWhiteSpace(name))throw Invalid();
        PathRules.CheckRelative(name);
        var ext=Path.GetExtension(name);
        if(name.Contains('/')||name.Contains('~')||name.Split('\\').Length>8||
           !(Known.Contains(ext,StringComparer.OrdinalIgnoreCase)||area.Folder=="DinoExports"&&string.Equals(ext,".ini",StringComparison.OrdinalIgnoreCase)))
            throw Invalid();
    }
    static (string Name,FileInfo File)[] Inventory(AsaArea area,string root)
    {
        area.Validate();PathRules.CheckNoLinks(root);
        if(!Directory.Exists(root))return [];
        var result=new List<(string,FileInfo)>();
        var folders=new Stack<DirectoryInfo>();folders.Push(new(root));
        int limit=0;
        while(folders.TryPop(out var folder)){
            PathRules.CheckNoLinks(folder.FullName);
            foreach(var f in folder.EnumerateFileSystemInfos()){
                if(++limit>MaxCount||(f.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline|FileAttributes.Encrypted))!=0)throw Invalid();
                var key=Path.GetRelativePath(root,f.FullName);PathRules.CheckRelative(key);
                if(key.Split('\\').Length>8)throw Invalid();
                if(f is DirectoryInfo d){folders.Push(d);continue;}
                var file=(FileInfo)f;
                if(file.Length>256L*Storage.GiB)throw Invalid();
                Allowed(area,key);
                result.Add((key,file));
            }
        }
        return result.OrderBy(x=>x.Item1,StringComparer.OrdinalIgnoreCase).ToArray();
    }
    static AsaWorldMeta Metadata(AsaCopy copy)
    {
        copy.Area.Validate();
        if(copy.Id==Guid.Empty)throw Invalid();
        string path=Path.Combine(copy.DirectoryName,"world.json");PathRules.CheckNoLinks(path);
        using var file=SingleFile.OpenStable(path);
        if(file.Length is <10 or >MaxIndex)throw Invalid();
        var meta=JsonSerializer.Deserialize<AsaWorldMeta>(file,LocalStore.Json)??throw Invalid();
        if(meta.Format!=1||meta.Folder!=copy.Area.Folder||meta.Server!=copy.Area.Server||meta.Time<=0||meta.Time>=DateTime.MaxValue.Ticks||
            meta.Files is not {Length:>0 and <=MaxCount}||!Directory.Exists(copy.Content))throw Invalid();
        PathRules.CheckNoLinks(copy.Content);
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var item in meta.Files){
            if(item==null||!seen.Add(item.File)||item.Hash is not {Length:64}||!item.Hash.All(char.IsAsciiHexDigitUpper)||
               item.Time<=0||item.Time>=DateTime.MaxValue.Ticks||item.Length is <0 or >274877906944L)throw Invalid();
            Allowed(copy.Area,item.File);
        }
        return meta;
    }
    internal static AsaShelf Inspect(Library lib,bool server, CancellationToken ct)
    {
        var areas=(server?new[]{"SavedArks"}:Solo).Select(n=>new AsaArea(lib,server,n)).ToArray();
        var live=new List<AsaLive>();var copies=new List<AsaCopy>();int failed=0;
        foreach(var area in areas){
            ct.ThrowIfCancellationRequested();
            var list=Inventory(area,area.Source);
            if(list.Length>0)live.Add(new(area,list.Sum(x=>x.File.Length),list.Length,list.Max(x=>x.File.LastWriteTimeUtc.Ticks)));
        }
        string store=areas[0].Store;
        if(Directory.Exists(store)){
            foreach(var folder in new DirectoryInfo(store).EnumerateDirectories().Take(5000)){
                ct.ThrowIfCancellationRequested();
                if(!Guid.TryParseExact(folder.Name,"N",out var id))continue;
                try{
                    PathRules.CheckNoLinks(folder.FullName);
                    string path=Path.Combine(folder.FullName,"world.json");
                    var index=LocalStore.Read<AsaWorldMeta>(path,MaxIndex);
                    var area=areas.FirstOrDefault(x=>x.Folder==index.Folder)??throw Invalid();
                    var draft=new AsaCopy(area,id,0,0,0);
                    var meta=Metadata(draft);
                    copies.Add(draft with{Time=meta.Time,Count=meta.Files.Length,Size=meta.Files.Sum(x=>x.Length)});
                }catch(Exception ex)when(ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException){failed++;}
            }
        }
        return new(live.ToArray(),copies.OrderByDescending(x=>x.Time).ToArray(),failed);
    }
    // On a cancelled copy only discard the individual handles we created. In
    // particular, never delete the old live folder that was moved aside in Restore.
    sealed class PendingCopy(string data):IDisposable
    {
        readonly Dictionary<string,Stamp> written=new(StringComparer.OrdinalIgnoreCase);
        internal void Track(FileStream file,string path)
        {
            if(!path.StartsWith(data+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw Invalid();
            written.Add(path,PatchStore.Identity(file,path));
        }
        public void Dispose()
        {
            if(!Directory.Exists(data))return;
            var folders=new HashSet<string>(StringComparer.OrdinalIgnoreCase){data};
            try{
                PathRules.CheckNoLinks(data);
                foreach(var (file,stamp) in written){
                    for(var parent=Path.GetDirectoryName(file);parent!=null&&parent.Length>data.Length;parent=Path.GetDirectoryName(parent))
                        folders.Add(parent);
                    if(!File.Exists(file))continue;
                    using(var owned=PatchStore.At(file,stamp,readOnly:true)){}
                    File.Delete(file);
                }
                folders.Add(Path.GetDirectoryName(data)!);
                foreach(var dir in folders.OrderByDescending(d=>d.Length)){
                    PathRules.CheckNoLinks(dir);
                    if(Directory.Exists(dir)&&!Directory.EnumerateFileSystemEntries(dir).Any())Directory.Delete(dir,false);
                }
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException or Win32Exception){}
        }
    }
    static SavedItem[] Read(AsaArea area,string root,Job job,string? destination=null,PendingCopy? own=null)
    {
        var list=Inventory(area,root);
        if(list.Length==0)throw Invalid();
        long size=list.Sum(f=>f.File.Length),done=0;
        if(destination!=null){
            Storage.RequireSpace(area.Store,size+list.Length*8192L,512L<<20);
            PathRules.CheckNoLinks(destination);
            if(Directory.Exists(destination)||File.Exists(destination))throw Invalid();
            Directory.CreateDirectory(destination);
        }
        var result=new List<SavedItem>();
        var buffer=ArrayPool<byte>.Shared.Rent(512<<10);
        try{
            foreach(var (name,item) in list){
                job.WaitAsync().GetAwaiter().GetResult();
                using var input=SingleFile.OpenStable(item.FullName,out var id);
                if(item.Length!=input.Length)throw Invalid();
                string? to=destination==null?null:PathRules.FileUnder(destination,name);
                if(to!=null){PathRules.CheckNoLinks(to);Directory.CreateDirectory(Path.GetDirectoryName(to)!);}
                using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                using(var output=to==null?null:PatchStore.At(to,create:true)){
                    if(output!=null)own!.Track(output,to!);
                    int n;
                    while((n=input.Read(buffer))!=0){
                        job.WaitAsync().GetAwaiter().GetResult();
                        hash.AppendData(buffer,0,n);output?.Write(buffer,0,n);done+=n;
                        if(job.Due)job.Report(new(to==null?L.S("Проверка"):L.S("Создать копию"),area.Title,done,size));
                    }
                    output?.Flush(true);
                }
                if(Storage.EnsureLocation(input.SafeFileHandle,item.FullName)!=id)throw Invalid();
                if(to!=null)File.SetLastWriteTimeUtc(to,item.LastWriteTimeUtc);
                result.Add(new(name,item.Length,item.LastWriteTimeUtc.Ticks,Convert.ToHexString(hash.GetHashAndReset())));
            }
        }finally{ArrayPool<byte>.Shared.Return(buffer);}
        if(done!=size)throw Invalid();
        return result.ToArray();
    }
    static void Match(SavedItem[] actual,SavedItem[] expected)
    {
        if(!actual.SequenceEqual(expected))throw Invalid();
    }
    static void CheckFree(AsaArea area,bool restore=false)
    {
        area.Validate();
        if((area.Server?SteamFiles.Running("ArkAscendedServer")||SteamFiles.Running("ArkAscendedServer_BE"):AsaInstall.Active())||
           PatchLedger.Pending(area.Lib))throw new IOException(L.S("Закрой ARK и локальный сервер на время копирования."));
        if(area.Server){
            var s=AsaServer.Read(area.Lib);
            if(s==null||restore&&!s.Ready)throw Invalid();
        }else if(AsaInstall.Read(area.Lib) is not {Ready:true}||area.Lib.IsTransferring)throw Invalid();
    }
    static void SaveMeta(AsaCopy copy,SavedItem[] items,string folder)
    {
        var meta=new AsaWorldMeta(1,copy.Area.Server,copy.Area.Folder,copy.Time,items);
        var bytes=JsonSerializer.SerializeToUtf8Bytes(meta,LocalStore.Json);
        if(bytes.Length>MaxIndex)throw Invalid();
        LocalStore.Write(Path.Combine(folder,"world.json"),bytes,false);
    }
    internal static AsaCopy Create(AsaArea area,Job job)
    {
        job.Token.ThrowIfCancellationRequested();
        CheckFree(area);
        var draft=new AsaCopy(area,Guid.NewGuid(),DateTime.UtcNow.Ticks,0,0);
        string temp=Path.Combine(area.Store,"copy-"+draft.Id.ToString("N"));
        string data=Path.Combine(temp,"data");
        using var own=new PendingCopy(data);
        var items=Read(area,area.Source,job,data,own);
        Match(Read(area,Path.Combine(temp,"data"),job),items);
        CheckFree(area);
        Match(Read(area,area.Source,job),items);
        SaveMeta(draft,items,temp);
        Directory.Move(temp,draft.DirectoryName);
        return draft with{Count=items.Length,Size=items.Sum(x=>x.Length)};
    }
    internal static AsaCopy? BeforeLaunch(Library lib,Job job)
    {
        var shelf=Inspect(lib,true,job.Token);
        var world=shelf.Live.SingleOrDefault();
        if(world==null)return null;
        CheckFree(world.Area,true);
        var latest=shelf.Copies.FirstOrDefault(c=>c.Area==world.Area);
        if(latest!=null&&latest.Count==world.Count&&latest.Size==world.Bytes){
            try{
                var meta=Metadata(latest);
                if(Read(world.Area,world.Area.Source,job).SequenceEqual(meta.Files)){
                    Verify(latest,job);
                    CheckFree(world.Area,true);
                    Match(Read(world.Area,world.Area.Source,job),meta.Files);
                    return latest;
                }
            }catch(Exception e)when(e is InvalidDataException or IOException or JsonException){ }
        }
        return Create(world.Area,job);
    }
    internal static void Verify(AsaCopy copy,Job job)
    {
        var meta=Metadata(copy);
        if(copy.Time!=meta.Time||copy.Size!=meta.Files.Sum(x=>x.Length)||copy.Count!=meta.Files.Length)throw Invalid();
        Match(Read(copy.Area,copy.Content,job),meta.Files);
    }
    // An abrupt exit between the two renames can leave the live folder
    // temporarily missing. Both versions remain in this library. Never auto-start
    // a new world in place of the displaced one or overwrite an external change.
    internal static PendingWorld? Interrupted(Library lib,bool server)
    {
        foreach(var folder in server?new[]{"SavedArks"}:Solo){
            var area=new AsaArea(lib,server,folder);
            area.Validate();
            if(Directory.Exists(area.Source)||!Directory.Exists(area.Store))continue;
            string prefix="restore-"+folder+"-";
            foreach(var path in Directory.EnumerateDirectories(area.Store,prefix+"*")){
                var ids=Path.GetFileName(path)[prefix.Length..].Split('-');
                if(ids.Length!=2||!Guid.TryParseExact(ids[0],"N",out var old)||!Guid.TryParseExact(ids[1],"N",out var selected))continue;
                var pending=new PendingWorld(area,old,selected);
                PathRules.CheckNoLinks(pending.Fresh);PathRules.CheckNoLinks(pending.Original.Content);
                if(Directory.Exists(pending.Fresh)&&Directory.Exists(pending.Original.Content))return pending;
            }
        }
        return null;
    }
    internal static void Resume(PendingWorld p,Job job)
    {
        var area=p.Area;
        CheckFree(area,true);
        if(p!=Interrupted(area.Lib,area.Server))throw Invalid();
        var original=Metadata(p.Original);
        var target=Metadata(new(area,p.Selected,0,0,0));
        Match(Read(area,p.Original.Content,job),original.Files);
        Match(Read(area,p.Fresh,job),target.Files);
        CheckFree(area,true);job.Token.ThrowIfCancellationRequested();
        if(p!=Interrupted(area.Lib,area.Server)||File.Exists(area.Source)||Directory.Exists(area.Source))throw Invalid();
        Directory.Move(p.Fresh,area.Source);
        if(!Directory.EnumerateFileSystemEntries(p.Work).Any())Directory.Delete(p.Work,false);
    }
    internal static AsaCopy? Restore(AsaCopy copy,Job job,Action? beforeSwap=null)
    {
        var area=copy.Area;CheckFree(area,true);
        var meta=Metadata(copy);
        if(copy.Time!=meta.Time||copy.Size!=meta.Files.Sum(x=>x.Length)||copy.Count!=meta.Files.Length)throw Invalid();
        var move=new PendingWorld(area,Guid.NewGuid(),copy.Id);
        string temp=move.Work,fresh=move.Fresh;
        using var own=new PendingCopy(fresh);
        Match(Read(area,copy.Content,job,fresh,own),meta.Files);
        Match(Read(area,fresh,job),meta.Files);
        AsaCopy? safety=null;SavedItem[] priorItems=[];
        if(Directory.Exists(area.Source)){
            var prior=Inventory(area,area.Source);
            if(prior.Length==0){
                if(Directory.EnumerateFileSystemEntries(area.Source).Any())throw Invalid();
            }else{
                priorItems=Read(area,area.Source,job);
                safety=new AsaCopy(area,move.Previous,DateTime.UtcNow.Ticks,priorItems.Sum(x=>x.Length),priorItems.Length);
            }
        }
        CheckFree(area,true);job.Token.ThrowIfCancellationRequested();
        string parent=Path.GetDirectoryName(area.Source)!;
        Directory.CreateDirectory(parent);
        string displaced=safety?.Content??Path.Combine(temp,"original");
        if(safety!=null)Match(Read(area,area.Source,job),priorItems);
        else if(Directory.Exists(area.Source)&&Directory.EnumerateFileSystemEntries(area.Source).Any())throw Invalid();
        CheckFree(area,true);job.Token.ThrowIfCancellationRequested();
        bool held=Directory.Exists(area.Source);
        if(safety!=null)SaveMeta(safety,priorItems,safety.DirectoryName);
        if(held)Directory.Move(area.Source,displaced);
        try{
            beforeSwap?.Invoke();
            Directory.Move(fresh,area.Source);
        }catch{
            if(held&&!Directory.Exists(area.Source)){
                Directory.Move(displaced,area.Source);
                if(safety!=null)Directory.Move(safety.DirectoryName,Path.Combine(temp,"unused"));
            }
            throw;
        }
        if(held&&safety==null&&!Directory.EnumerateFileSystemEntries(displaced).Any())Directory.Delete(displaced,false);
        if(!Directory.EnumerateFileSystemEntries(temp).Any())Directory.Delete(temp,false);
        return safety;
    }
}
