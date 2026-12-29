using Microsoft.Win32;
using SteamKit2;
namespace ArkLite;
internal record Library(string Root,uint AppId=Catalog.App)
{
    internal bool IsAsa=>AppId switch{AsaInstall.Id=>true,Catalog.App=>false,_=>throw new ArgumentOutOfRangeException(nameof(AppId))};
    internal Library For(uint id)=>this with{AppId=id};
    internal string Apps=>Path.Combine(Root,"steamapps");
    internal string Acf=>Path.Combine(Apps,IsAsa?AsaInstall.ManifestFile:Catalog.Acf);
    internal string Game=>Path.Combine(Apps,"common",IsAsa?AsaInstall.Folder:"ARK");
    internal string Work=>Path.Combine(Apps,IsAsa?"ArkLite-2399830":"ArkLite-346110");
    internal string Stage=>Path.Combine(Work,"payload");
    internal string Parts=>Path.Combine(Work,"partial");
    internal string Recipe=>Path.Combine(Work,"transfer.json");
    internal string Journal=>Path.Combine(Work,"compression-v1.tsv");
    internal long Free {get{try{return Storage.Free(Root);}catch{return 0;}}}
    internal string Short => Path.GetPathRoot(Root)!.TrimEnd('\\');
    internal string Signature=>L.F($"{Short}    ·    {Catalog.GiB(Free)} свободно");
    internal bool IsTransferring => IsAsa?AsaInstall.HasTransfer(this):new[]{Path.Combine(Apps,"downloading","346110"),Path.Combine(Apps,"temp","346110")}
        .Any(p=>Directory.Exists(p) && Directory.EnumerateFileSystemEntries(p).Any());
    internal void ReadyForNew(bool allowStaged=false)
    {
        PathRules.RequireNtfs(Root);
        if(!Directory.Exists(Apps))throw new IOException(L.S("Сначала добавь диск в Steam → Настройки → Хранилище."));
        PathRules.CheckNoLinks(Work);PathRules.CheckNoLinks(Game);
        if(File.Exists(Acf)||IsTransferring || !allowStaged && (File.Exists(Game)||Directory.Exists(Game)))
            throw new IOException(L.S("В этой библиотеке уже есть ARK или её загрузка. Для существующей игры используй режим Steam."));
    }
}
internal record Installed(Library Lib, string BranchId,uint Build,uint Flags,long Raw,Dictionary<uint,ulong> Depots, string Version,
    long Received=0,long Expected=0,long Staged=0,long ToStage=0)
{
    internal Branch? Branch=>BranchId switch{"public"=>ArkLite.Branch.Public,"preaquatica"=>ArkLite.Branch.PreAquatica,_=>null};
    internal bool Complete=>Flags==4 && Depots.ContainsKey(Catalog.Base) && Build>0
        && File.Exists(Path.Combine(Lib.Game,Catalog.Exe)) && Directory.Exists(Path.Combine(Lib.Game,"ShooterGame","Content"));
    internal string Mark=>$"{BranchId}|{Build}|{Flags}|"+string.Join(';',Depots.OrderBy(x=>x.Key).Select(x=>$"{x.Key}:{x.Value}"));
    internal bool Matches(Selection selection) => Branch==selection.Branch && selection.Depots.All(Depots.ContainsKey)
        && !Catalog.Packs.Any(p=>Depots.ContainsKey(p.Depot)&&!selection.Depots.Contains(p.Depot));
    internal static Installed? Read(Library lib)
    {
        if(!File.Exists(lib.Acf))return null;
        var kv=SteamFiles.ReadKv(lib.Acf);
        if(kv["appid"].AsUnsignedInteger()!=Catalog.App || !string.Equals(kv["installdir"].Value,"ARK",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(L.S("Steam указал нестандартную папку приложения 346110. Проверь установку ARK в Steam."));
        var depots=kv["InstalledDepots"].Children.Where(d=>uint.TryParse(d.Name,out _)).ToDictionary(d=>uint.Parse(d.Name!),d=>d["manifest"].AsUnsignedLong());
        string branch=kv["MountedConfig"]["BetaKey"].Value ?? kv["UserConfig"]["BetaKey"].Value ?? "public";
        if(string.IsNullOrWhiteSpace(branch))branch="public";
        string version="";
        try{
            var file=Path.Combine(lib.Game,"version.txt");
            if(File.Exists(file)&&new FileInfo(file).Length<100) {
                var value=File.ReadAllText(file).Trim();
                if(value.All(c=>char.IsAsciiDigit(c)||c=='.')) version=value;
            }
        }catch(IOException){}
        return new(lib,branch.ToLowerInvariant(),kv["buildid"].AsUnsignedInteger(),kv["StateFlags"].AsUnsignedInteger(),
            kv["SizeOnDisk"].AsLong(),depots,version,kv["BytesDownloaded"].AsLong(),kv["BytesToDownload"].AsLong(),
            kv["BytesStaged"].AsLong(),kv["BytesToStage"].AsLong());
    }
}
internal static class SteamFiles
{
    internal static KeyValue ReadKv(string path)
    {
        using var s=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        if(s.Length>8*1024*1024)throw new IOException(L.S("Слишком большой файл настроек Steam."));
        using var reader=new StreamReader(s,Encoding.UTF8,true);
        return KeyValue.LoadFromString(reader.ReadToEnd())??throw new InvalidDataException(L.S("Steam обновляет список игр. Повтори через несколько секунд."));
    }
    internal static string? Root()
    {
        var roots=new List<string?>();
        foreach(var hive in new[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine}) foreach(var view in new[]{RegistryView.Registry32,RegistryView.Registry64}) {
            try{
                using var reg=RegistryKey.OpenBaseKey(hive,view);
                using var key=reg.OpenSubKey(@"Software\Valve\Steam");
                roots.Add(key?.GetValue(hive==RegistryHive.LocalMachine?"InstallPath":"SteamPath") as string);
            }catch(UnauthorizedAccessException) {}
        }
        roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam"));
        foreach(var r in roots.Where(r=>!string.IsNullOrWhiteSpace(r))) {
            string root=Path.GetFullPath(r!);
            if(File.Exists(Path.Combine(root,"steam.exe")))return Path.TrimEndingDirectorySeparator(root);
        }
        return null;
    }
    internal static List<Library> Libraries(string? steam)
    {
        var result=new List<Library>();
        if(string.IsNullOrEmpty(steam))return result;
        void Add(string? root)
        {
            if(string.IsNullOrWhiteSpace(root)||!Path.IsPathFullyQualified(root)||root.StartsWith(@"\\")||!Directory.Exists(Path.Combine(root,"steamapps")))return;
            string full=Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
            if(!result.Any(l=>l.Root.Equals(full,StringComparison.OrdinalIgnoreCase)))result.Add(new Library(full));
        }
        Add(steam);
        var file=Path.Combine(steam,"steamapps","libraryfolders.vdf");
        if(File.Exists(file)) {
            foreach(var lib in ReadKv(file).Children.Where(v=>int.TryParse(v.Name,out _))) Add(lib["path"].Value??lib.Value);
        }
        return result;
    }
    // Prefer secondary drives. A single-drive PC must still be able to select its Steam library.
    internal static Library[] InstallOrder(IEnumerable<Library> libraries,Func<Library,long> available)=>
        libraries.OrderBy(l=>l.Short.Equals("C:",StringComparison.OrdinalIgnoreCase)).ThenByDescending(available).ToArray();
    internal static bool Running(string name)
    {
        Process[] procs=Process.GetProcessesByName(name);
        try{return procs.Length>0;}finally{foreach(var p in procs)p.Dispose();}
    }
    internal static bool GameActive()=>GameActivity.Read().Evolved;
    internal static void EnsureQuiet(Installed initial)
    {
        if(GameActive())throw new IOException(L.S("Закрой ARK и локальный сервер на время сжатия."));
        var now=Installed.Read(initial.Lib);
        if(now is null||now.Mark!=initial.Mark||!now.Complete||initial.Lib.IsTransferring)
            throw new IOException(L.S("Steam изменил состояние установки. Дождись завершения обновления и продолжи."));
    }
    internal static void EnsureFresh(Library selected,bool readyToRegister=false)
    {
        var active=GameActivity.Read();
        if(active.Steam||(selected.IsAsa?active.Ascended:active.Evolved))throw new IOException(L.S("Для установки по частям выйди из настольного Steam через меню Steam → Выход и закрой ARK. Повтори попытку."));
        var libs=Libraries(Root()).Select(l=>l.For(selected.AppId)).ToList();
        if(!libs.Contains(selected))throw new IOException(L.S("Steam больше не видит эту библиотеку."));
        if(libs.Any(l=>File.Exists(l.Acf)||l.IsTransferring))throw new IOException(L.S("Steam уже устанавливает ARK или игра найдена. Продолжи через обычный Steam."));
        selected.ReadyForNew(readyToRegister&&selected.IsAsa&&AsaDelivery.Pending(selected));
    }
    internal static void Open(string uri)
    {
        if(!uri.StartsWith("steam://",StringComparison.Ordinal))throw new ArgumentException();
        if(Libraries(Root()).Any(Delta.PatchLedger.Pending))
            throw new IOException(L.S("Сначала заверши обновление Ascended или верни прежнюю версию."));
        Process.Start(new ProcessStartInfo(uri){UseShellExecute=true})?.Dispose();
    }
}
