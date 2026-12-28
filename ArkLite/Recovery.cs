using System.IO.Compression;
using System.Buffers;
namespace ArkLite;

internal sealed record WorldFolderInfo(string Name,int Count,long Bytes,long LastUtc,string Fingerprint);
internal sealed record SavedItem(string File,long Length,long Time,string Hash);
internal sealed record Snapshot(int Format,string Folder,long Time,List<SavedItem> Items);
internal sealed record ArchiveInfo(string Path,string Folder,long Time,long Size,int Count,bool Managed=false);
internal static class Recovery
{
    const long Spare=512L*1024*1024;
    static readonly string[] Skip=["config","logs","crashes","backup","backups","persistentdownloaddir","cookedsandboxes","screenshots","collections","localization","webcache","binaries","mods","steamapps"];
    static readonly string[] Suffixes=[".ark",".arkprofile",".arktribe",".profilebak",".tribebak",".arkbak",".arkprofilebak",".arktribebak",".arktributetribe",".playerdata",".arkdino",".arkcluster",".arkcharactersetting"];
    internal static bool WorldFolder(string? name)
    {
        if(string.IsNullOrEmpty(name)||name.StartsWith('.')||name.StartsWith("_arklite-",StringComparison.OrdinalIgnoreCase)||Skip.Contains(name,StringComparer.OrdinalIgnoreCase))return false;
        try{return Verified.Folder(name)==name;}catch(InvalidDataException){return false;}
    }
    internal static string Store(string root)=>Path.Combine(root,"ArkLite-346110","Worlds");
    static bool SaveFile(string name)=>name.Length<241&&Path.GetFileName(name)==name&&!name.Contains('/')&&!name.Contains('\\')&&
        Suffixes.Contains(Path.GetExtension(name),StringComparer.OrdinalIgnoreCase);
    static string Source(string root,string name){
        if(!WorldFolder(name))throw new InvalidDataException(L.S("Неподдерживаемая папка сохранений."));
        string path=PathRules.FileUnder(GameSettings.Saved(root),name);
        PathRules.CheckNoLinks(path);return path;
    }
    static FileInfo[] Content(string path){
        if(!Directory.Exists(path))return [];
        PathRules.CheckNoLinks(path);
        var files=new DirectoryInfo(path).EnumerateFiles().Where(x=>SaveFile(x.Name)).OrderBy(x=>x.Name,StringComparer.OrdinalIgnoreCase).ToArray();
        if(files.Length>30000||files.Any(f=>(f.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0))
            throw new InvalidDataException(L.S("Слишком много файлов или в папке есть ссылки."));
        return files;
    }
    internal static void CheckServerWorld(string root,ServerPlan plan)
    {
        string folder=Source(root,plan.Checked().Save);
        if(!Directory.Exists(folder))return;
        var files=Content(folder);
        if(files.Length==0&&Directory.EnumerateFileSystemEntries(folder).Any())
            throw new IOException(L.S("В папке уже есть другие файлы. Выбери папку сохранений сервера или пустую папку."));
        var known=files.Where(f=>f.Extension.Equals(".ark",StringComparison.OrdinalIgnoreCase))
            .Select(f=>Worlds.Find(Path.GetFileNameWithoutExtension(f.Name))).OfType<World>().ToList();
        if(known.Count>0&&!known.Contains(plan.Info.World))
            throw new IOException(L.S("В этом каталоге есть сохранение другой карты. Проверь карту и папку мира или создай отдельный каталог."));
    }
    static void DropTemporary(string path)
    {
        try{
            PathRules.CheckNoLinks(path);
            if(File.Exists(path))File.Delete(path);
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException or Win32Exception){}
    }
    internal static WorldFolderInfo Inspect(string root,string folder)
    {
        var files=Content(Source(root,folder));
        string info=string.Join("\n",files.Select(f=>f.Name+"|"+f.Length+"|"+f.LastWriteTimeUtc.Ticks));
        return new(folder,files.Length,files.Sum(s=>s.Length),files.Select(s=>s.LastWriteTimeUtc.Ticks).DefaultIfEmpty(0).Max(),
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(info))));
    }
    internal static WorldFolderInfo[] Find(string root)
    {
        string saved=GameSettings.Saved(root);
        PathRules.CheckNoLinks(saved);if(!Directory.Exists(saved))return [];
        var list=new List<WorldFolderInfo>();
        foreach(var dir in new DirectoryInfo(saved).EnumerateDirectories()){
            if(!WorldFolder(dir.Name)||dir.Attributes.HasFlag(FileAttributes.ReparsePoint)||dir.Name.Contains("Backup",StringComparison.OrdinalIgnoreCase))continue;
            try{var w=Inspect(root,dir.Name);if(w.Count>0)list.Add(w);}catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){}
        }
        return list.OrderByDescending(w=>w.LastUtc).ToArray();
    }
    static string Copy(Stream input,Stream output,long expected,Action<int> advance,CancellationToken ct)
    {
        using var hasher=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buf=ArrayPool<byte>.Shared.Rent(262144);
        try{
            long bytes=0;int n;
            while((n=input.Read(buf))>0){
                ct.ThrowIfCancellationRequested();
                if((bytes+=n)>expected)throw new InvalidDataException(L.S("Размер файла изменился."));
                hasher.AppendData(buf,0,n);output.Write(buf,0,n);advance(n);
            }
            if(bytes!=expected)throw new InvalidDataException(L.S("Файл записан не полностью."));
            return Convert.ToHexString(hasher.GetHashAndReset());
        }finally{ArrayPool<byte>.Shared.Return(buf);}
    }
    static Snapshot Metadata(ZipArchive zip)
    {
        var meta=zip.GetEntry("world.json");
        if(meta==null||meta.Length>20L*1024*1024)throw new InvalidDataException(L.S("Не найдена опись архива."));
        using var body=meta.Open();
        var state=JsonSerializer.Deserialize<Snapshot>(body,LocalStore.Json);
        if(state==null||state.Format!=1||!WorldFolder(state.Folder)||state.Items==null||state.Items.Count is 0 or >30000||
            state.Items.Count+1!=zip.Entries.Count||state.Time<0||state.Time>DateTime.MaxValue.Ticks)
            throw new InvalidDataException(L.S("Неизвестный формат копии."));
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var item in state.Items){
            if(item==null||string.IsNullOrEmpty(item.File)||!SaveFile(item.File)||!seen.Add(item.File)||item.Length is <0 or >137438953472L||
               item.Time<0||item.Time>DateTime.MaxValue.Ticks||item.Hash is not {Length:64}||zip.GetEntry("saved/"+item.File)?.Length!=item.Length)
                throw new InvalidDataException(L.S("Проверь имена и размеры файлов резервной копии."));
            PathRules.CheckRelative(item.File);
        }
        return state;
    }
    internal static bool SameWorld(ZipArchive zip,ArchiveInfo entry)
    {
        var meta=Metadata(zip);
        return meta.Folder==entry.Folder&&meta.Time==entry.Time&&meta.Items.Count==entry.Count;
    }
    internal static ArchiveInfo[] Archives(string location)
    {
        var list=new List<ArchiveInfo>();PathRules.CheckNoLinks(location);
        if(!Directory.Exists(location))return [];
        foreach(var file in new DirectoryInfo(location).EnumerateFiles("world-*.zip").OrderByDescending(f=>f.LastWriteTimeUtc)){
            if(file.Attributes.HasFlag(FileAttributes.ReparsePoint))continue;
            try{
                using var f=SingleFile.OpenStable(file.FullName);using var zip=new ZipArchive(f,ZipArchiveMode.Read);
                var m=Metadata(zip);list.Add(new(file.FullName,m.Folder,m.Time,file.Length,m.Items.Count,
                    zip.Comment==AutoCopies.Marker&&AutoCopies.Named(file.FullName,m.Time)));
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or Win32Exception){}
        }
        return list.OrderByDescending(a=>a.Time).ToArray();
    }
    // Never include game configuration (which can contain server credentials) or unrelated folders.
    internal static ArchiveInfo Create(string root,string folder,string location,Job job,long reserve=Spare,long? autoLimit=null)
    {
        string source=Source(root,folder);var state=Inspect(root,folder);
        var files=Content(source);
        if(files.Length==0)throw new IOException(L.S("В выбранной папке ещё нет сохранений."));
        PathRules.CheckNoLinks(location);
        if(Path.TrimEndingDirectorySeparator(Path.GetFullPath(location)).Equals(source,StringComparison.OrdinalIgnoreCase)||
            Path.GetFullPath(location).StartsWith(source+@"\",StringComparison.OrdinalIgnoreCase))throw new IOException(L.S("Копия не должна находиться в мире."));
        Directory.CreateDirectory(location);
        Storage.RequireSpace(location,state.Bytes+(32L<<20),reserve);
        long tick=DateTime.UtcNow.Ticks;
        string basename="world-"+tick+"-"+Guid.NewGuid().ToString("N");
        string tmp=Path.Combine(location,basename+".partial");
        string result=Path.Combine(location,basename+".zip");
        var snapshot=new Snapshot(1,folder,tick,[]);long done=0;
        bool created=false;
        try{
            using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                created=true;Storage.EnsureLocation(stream.SafeFileHandle,tmp);
                using var zip=new ZipArchive(stream,ZipArchiveMode.Create,true,Encoding.UTF8);
                if(autoLimit.HasValue)zip.Comment=AutoCopies.Marker;
                foreach(var info in files){
                    job.WaitAsync().GetAwaiter().GetResult();
                    PathRules.CheckRelative(info.Name);
                    using var input=SingleFile.OpenStable(info.FullName);
                    using var entry=zip.CreateEntry("saved/"+info.Name,CompressionLevel.Fastest).Open();
                    string hash=Copy(input,entry,info.Length,n=>{
                        done+=n;if(job.Due)job.Report(new(L.S("Копирую мир"),info.Name,done,2*state.Bytes));
                    },job.Token);
                    snapshot.Items.Add(new(info.Name,info.Length,info.LastWriteTimeUtc.Ticks,hash));
                }
                using var data=zip.CreateEntry("world.json").Open();JsonSerializer.Serialize(data,snapshot,LocalStore.Json);
            }
            using(var stream=SingleFile.OpenStable(tmp))
            using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
                if(autoLimit is long limit){
                    if(stream.Length>limit)throw new IOException(L.S("Копия больше лимита. Увеличь лимит автокопий. Прежние архивы сохранены."));
                    result=Path.Combine(location,basename+"-auto-"+AutoCopies.Digest(stream,job.Token)+".zip");
                }
                var meta=Metadata(zip);
                foreach(var item in meta.Items){
                    job.WaitAsync().GetAwaiter().GetResult();
                    using var input=zip.GetEntry("saved/"+item.File)!.Open();
                    if(Copy(input,Stream.Null,item.Length,n=>{
                        done+=n;if(job.Due)job.Report(new(L.S("Проверяю копию"),item.File,done,2*state.Bytes));
                    },job.Token)!=item.Hash)throw new InvalidDataException(L.S("Не совпала контрольная сумма резервной копии."));
                }
            }
            if(!Equals(state,Inspect(root,folder)))throw new IOException(L.S("Пока создавалась копия, мир изменился. Повтори после записи сохранений."));
            job.Token.ThrowIfCancellationRequested();File.Move(tmp,result,false);
            created=false;
        }finally{if(created)DropTemporary(tmp);}
        return new(result,folder,tick,new FileInfo(result).Length,files.Length,autoLimit.HasValue);
    }
    // Restore from this installation's backup directory only. The former world is retained in full.
    internal static string Restore(string root,string location,ArchiveInfo choice,Job job,long reserve=Spare)
    {
        if(SteamFiles.GameActive())throw new IOException(L.S("Закрой игру и сервер перед восстановлением."));
        if(!Path.GetFullPath(Path.GetDirectoryName(choice.Path)!).Equals(Path.GetFullPath(location),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
        PathRules.CheckNoLinks(choice.Path);
        using var f=SingleFile.OpenStable(choice.Path);
        using var zip=new ZipArchive(f,ZipArchiveMode.Read);
        var m=Metadata(zip);
        if(m.Folder!=choice.Folder||m.Time!=choice.Time)throw new InvalidDataException(L.S("Архив изменился."));
        string dest=Source(root,m.Folder);
        var before=Inspect(root,m.Folder);
        if(Directory.Exists(dest)&&before.Count==0&&Directory.EnumerateFileSystemEntries(dest).Any())
            throw new IOException(L.S("В целевой папке найдены посторонние файлы."));
        long total=m.Items.Sum(i=>i.Length),done=0;Storage.RequireSpace(root,total+(16L<<20),reserve);
        string name=Guid.NewGuid().ToString("N")[..12];
        string stage=Path.Combine(GameSettings.Saved(root),"_arklite-load-"+name);
        string old=Path.Combine(GameSettings.Saved(root),"_arklite-before-"+name);
        if(Directory.Exists(stage)||Directory.Exists(old))throw new IOException(L.S("Имя временной папки занято."));
        Directory.CreateDirectory(stage);PathRules.CheckNoLinks(stage);
        var temporary=new List<string>();bool doneMoving=false;
        try{
            foreach(var item in m.Items){
                job.WaitAsync().GetAwaiter().GetResult();
                var file=PathRules.FileUnder(stage,item.File);
                using var input=zip.GetEntry("saved/"+item.File)!.Open();
                using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    temporary.Add(file);Storage.EnsureLocation(output.SafeFileHandle,file);
                    if(Copy(input,output,item.Length,n=>{done+=n;if(job.Due)job.Report(new(L.S("Восстанавливаю сохранение"),item.File,done,total));},job.Token)!=item.Hash)
                        throw new InvalidDataException(L.S("Архив изменён. Текущий мир не затронут."));
                    output.Flush(true);
                }
                File.SetLastWriteTimeUtc(file,new DateTime(item.Time,DateTimeKind.Utc));
            }
            if(SteamFiles.GameActive()||!Equals(before,Inspect(root,m.Folder)))throw new IOException(L.S("Запущена игра или мир изменился. Восстановление остановлено."));
            job.Token.ThrowIfCancellationRequested();
            bool exists=Directory.Exists(dest);
            if(exists)Directory.Move(dest,old);
            try{Directory.Move(stage,dest);}
            catch{if(exists&&!Directory.Exists(dest))Directory.Move(old,dest);throw;}
            doneMoving=true;
            return exists?old:"";
        }finally{
            if(!doneMoving){
                foreach(string path in temporary)DropTemporary(path);
                try{PathRules.CheckNoLinks(stage);Directory.Delete(stage,false);}
                catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException or Win32Exception){}
            }
        }
    }
}
