namespace ArkLite;

internal enum CrashKind { Unknown, Memory, VideoMemory, Display, Storage, Mod, Content }
internal sealed record CrashHint(CrashKind Kind,DateTime Utc)
{
    internal bool Fresh(DateTime now,long reviewed)=>Utc.Ticks>reviewed&&Utc<=now&&now-Utc<=TimeSpan.FromHours(72);
    internal (string Title,string Advice) Explain()=>Kind switch{
        CrashKind.Memory=>(L.S("Похоже, не хватило памяти"),L.S("Закрой лишние программы и попробуй снова. Если вылет повторится, проверь размер файла подкачки Windows.")),
        CrashKind.VideoMemory=>(L.S("Возможно, не хватило видеопамяти"),L.S("Уменьши качество текстур и разрешение. Закрой другие игры и попробуй загрузить ту же карту.")),
        CrashKind.Display=>(L.S("Возможен сбой видеодрайвера"),L.S("Перезапусти ПК и проверь обновления драйвера видеокарты. Если включён разгон, попробуй обычные настройки.")),
        CrashKind.Storage=>(L.S("Возможно, закончилось место"),L.S("Проверь свободное место на диске с ARK и на системном диске. Не удаляй папку Saved.")),
        CrashKind.Mod=>(L.S("Возможна проблема с модом"),L.S("Сверь моды с сервером и дождись загрузки в Steam. Перед изменением списка модов сделай копию мира.")),
        CrashKind.Content=>(L.S("Возможна ошибка файлов игры"),L.S("Сделай копию мира. В Steam открой свойства ARK, затем «Установленные файлы» и проверь целостность файлов.")),
        _=>(L.S("Точная причина неизвестна"),L.S("Сделай копию мира. Проверь обновления модов и целостность файлов игры в Steam. Вспомни, что менялось перед вылетом."))
    };
}

// Only classify explicit failure messages. Never persist or display raw log lines,
// paths, IPs, launch arguments or exception data. No XML parsing or network I/O.
internal static class GameCrashes
{
    internal const int Tail=128*1024;
    internal static CrashKind? Classify(string text,bool report=false)
    {
        int Last(string token)=>text.LastIndexOf(token,StringComparison.OrdinalIgnoreCase);
        string[] signals=["fatal error","unhandled exception","unhandledexception","lowlevelfatalerror","critical error",
            "assertion failed:","exception_access_violation","out of video memory","ran out of memory allocating",
            "d3d device being lost","<errorMessage>"];
        int at=signals.Max(Last);
        if(at<0&&!report)return null;
        // Limit hints to the failure's context rather than unrelated startup noise.
        if(at>2048)text=text[(at-2048)..];
        bool Has(params string[] words)=>words.Any(w=>text.Contains(w,StringComparison.OrdinalIgnoreCase));
        if(Has("out of video memory","out of graphics memory","video memory exhausted","gpu memory allocation failed"))return CrashKind.VideoMemory;
        if(Has("ran out of memory","out of memory","outofmemory","paging file is too small","not enough memory","pagefile is too small"))return CrashKind.Memory;
        if(Has("dxgi_error_device","d3d device being lost","d3d device lost","d3d11util.cpp","device_removed","device_hung"))return CrashKind.Display;
        if(Has("disk full","no space left on device","not enough space on the disk","error_disk_full"))return CrashKind.Storage;
        if(Has("mod version mismatch","failed to load mod","invalid mod","mod file corrupted")||
           (Has("/mods/",@"\Mods\")&&Has("failed to load","can't find file","serialization error","corrupt")))return CrashKind.Mod;
        if(Has("corrupt data","corrupt file","corrupt pak","serialization error","failed to decompress","failed to read file","bad archive"))return CrashKind.Content;
        return CrashKind.Unknown;
    }
    static bool FileError(Exception e)=>e is IOException or InvalidDataException or UnauthorizedAccessException or Win32Exception or ArgumentException;
    static IEnumerable<(FileInfo File,bool Crash)> Candidates(string saved)
    {
        var logs=new DirectoryInfo(Path.Combine(saved,"Logs"));
        PathRules.CheckNoLinks(logs.FullName);
        if(logs.Exists){
            foreach(var file in logs.EnumerateFiles("*.log").Where(f=>(f.Name.StartsWith("ShooterGame",StringComparison.OrdinalIgnoreCase)||f.Name.StartsWith("ArkAscended",StringComparison.OrdinalIgnoreCase))&&!f.Name.Contains("Server",StringComparison.OrdinalIgnoreCase))
                .Take(1024).OrderByDescending(f=>f.LastWriteTimeUtc).Take(8))yield return(file,false);
        }
        var crashes=new DirectoryInfo(Path.Combine(saved,"Crashes"));
        PathRules.CheckNoLinks(crashes.FullName);
        if(!crashes.Exists)yield break;
        foreach(var dir in crashes.EnumerateDirectories().Where(d=>(d.Attributes&FileAttributes.ReparsePoint)==0)
           .Take(512).OrderByDescending(d=>d.LastWriteTimeUtc).Take(4)){
            PathRules.CheckNoLinks(dir.FullName);
            foreach(var name in new[]{"CrashContext.runtime-xml","ShooterGame.log","ArkAscended.log"}){
                var f=new FileInfo(Path.Combine(dir.FullName,name));
                if(f.Exists)yield return(f,true);
            }
        }
    }
    internal static CrashHint? Read(string game,out bool incomplete)
    {
        incomplete=false;
        CrashHint? best=null;
        try{
            foreach(var (file,report) in Candidates(GameSettings.Saved(game))){
                try{
                    if(file.Length<=0||file.LastWriteTimeUtc>DateTime.UtcNow.AddMinutes(1)||
                      (file.Attributes&FileAttributes.ReparsePoint)!=0)continue;
                    PathRules.CheckNoLinks(file.FullName);
                    using var input=SingleFile.OpenStable(file.FullName);
                    int count=(int)Math.Min(Tail,input.Length);
                    if(count==0)continue;
                    input.Position=input.Length-count;
                    byte[] raw=new byte[count];input.ReadExactly(raw);
                    var encoding=count>=2&&(raw[0]==0xff&&raw[1]==0xfe||raw[1]==0)?Encoding.Unicode:Encoding.UTF8;
                    var kind=Classify(encoding.GetString(raw),report);
                    if(kind.HasValue&&(best==null||file.LastWriteTimeUtc>best.Utc||
                      (file.LastWriteTimeUtc==best.Utc&&best.Kind==CrashKind.Unknown)))
                        best=new(kind.Value,file.LastWriteTimeUtc);
                }catch(Exception error)when(FileError(error)){incomplete=true;}
            }
        }catch(Exception error)when(FileError(error)){incomplete=true;}
        return best;
    }
}

internal sealed record Readiness(long? Memory,long? Disk,ulong[]? Missing)
{
    // Advisory thresholds for starting an existing install, not system requirements.
    internal const long RamFloor=2L<<30,DiskFloor=5L<<30;
    internal bool LowRam=>Memory is >=0 and <RamFloor;
    internal bool LowDisk=>Disk is >=0 and <DiskFloor;
    internal bool Warn=>LowRam||LowDisk||Missing is {Length:>0};
    internal static Readiness Check(string root,ulong[]? mods=null)
    {
        long? disk=null,ram=null;ulong[]? missing=null;
        try{
            var (total,used)=LiveMeter.Memory();
            if(total>0&&used>=0&&total>=used)ram=total-used;
        }catch(Win32Exception){}
        try{disk=Storage.Free(root);}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException or Win32Exception or ArgumentException){}
        try{
            if(mods==null){
                var ini=new IniDoc(GameSettings.UserFile(root,false));
                var list=ini.Get(GameSettings.ServerSection,"ActiveMods")??ini.Get("/script/shootergame.shootergameusersettings","ActiveMods");
                mods=list?.Trim()=="0"?[]:Verified.Mods(list);
            }
            missing=mods.Length==0?[]:mods.Except(Workshop.Ready(root)).ToArray();
        }catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or Win32Exception or ArgumentException){}
        return new(ram,disk,missing);
    }
}
