using System.Text.RegularExpressions;
namespace ArkLite;

internal static class SmartPack
{
    internal static PackMode For(PackMode selected,string name,long bytes)
    {
        if(selected!=PackMode.Smart)return selected;
        if(bytes<=128*1024)return PackMode.Fast;
        var ext=Path.GetExtension(name.AsSpan());
        const StringComparison ci=StringComparison.OrdinalIgnoreCase;
        if(ext.Equals(".locres",ci)||ext.Equals(".sm4",ci)||ext.Equals(".sm5",ci)||ext.Equals(".splt",ci))return PackMode.Fast;
        if(bytes<2L*1024*1024||ext.Equals(".umap",ci)||ext.Equals(".uexp",ci)||ext.Equals(".level",ci))return PackMode.Balanced;
        return PackMode.Max;
    }
    internal static double Estimate(uint depot,double fast,double balanced,double max)
    {
        // Approximate combined mode from the fraction of eligible bytes routed to each algorithm.
        (double f,double b)=depot switch {
            346111=>(0.068115,0.221927),
            346114=>(0.200342,0.739355),
            375351=>(0.227566,0.772434),
            375354=>(0.264368,0.714415),
            375357=>(0.294366,0.705634),
            473851=>(0.284418,0.715582),
            473854=>(0.252165,0.690321),
            473857=>(0.215216,0.784784),
            1318685=>(0.269220,0.670915),
            1691801=>(0.204266,0.699091),
            1887561=>(0.211673,0.662722),
            _=>(.05,.23)
        };
        return f*fast+b*balanced+(1-f-b)*max;
    }
}
internal record OtherGame(Library Library,uint App,string Name,string Folder,uint Build,long Size)
{
    internal string Root=>Path.Combine(Library.Apps,"common",Folder);
    internal string Log=>Path.Combine(Library.Work,"SteamLite",App+".tsv");
    internal string Manifest=>Path.Combine(Library.Apps,$"appmanifest_{App}.acf");
    internal bool Unsupported=>App is 346110 or 376030 or 2399830 or 2430930 or 228980 or 250820;
}
internal record AssetList(OtherGame App,List<Candidate> Files,int Skipped)
{
    internal long Bytes=>Files.Where(f=>f.Packed==null).Sum(f=>f.Length);
    internal long Saved=>Files.Sum(f=>Math.Max(0,f.Length-f.Disk));
    internal int Owned=>Files.Count(f=>f.Owner!=null);
    internal long Need=>Files.Where(f=>f.Owner!=null).Sum(f=>Math.Max(0,f.Length-f.Disk));
}
internal static class OtherGames
{
    static readonly HashSet<string> extensions=new(StringComparer.OrdinalIgnoreCase){".pak",".vpk",".assets",".assetbundle",".ubulk",".uasset",".umap",".upk",".ucas",".tfc",".bundle",".unity3d",".bsa",".ba2",".wad",".pck",".vtex_c",".texture",".tga",".dds",".wem",".bnk",".bank"};
    static readonly HashSet<string> protect=new(StringComparer.OrdinalIgnoreCase){"bin","binaries","boot","scripts","saved","saves","save","savegames","savegame","gameSaves","userdata","logs","settings","cache","config","configs","plugins","profile","profiles","workshop","mods","mod","modding","addons","custom","screenshots","temp","updates","thirdparty","downloads","dlcache","commonredist","_commonredist","installers","support","launcher","system","easyanticheat","anticheat","battleye","redist","writable","backups","backup"};
    internal static bool Eligible(string relative,long length)
    {
        if(length<65536||length>=4L*Storage.GiB||Path.IsPathRooted(relative)||relative.Length>1400||relative.Contains(':')||!extensions.Contains(Path.GetExtension(relative)))return false;
        foreach(string p in relative.Split('/','\\')){
            if(p.Length==0||p.StartsWith('.')||p.StartsWith('~')||p.EndsWith(' ')||p.EndsWith('.')||protect.Contains(p)||
                p.Contains("anticheat",StringComparison.OrdinalIgnoreCase)||p.Contains("battleye",StringComparison.OrdinalIgnoreCase)||
                p.Contains("savegame",StringComparison.OrdinalIgnoreCase)||p.EndsWith("_mods",StringComparison.OrdinalIgnoreCase))return false;
        }
        return true;
    }
    internal static OtherGame? Read(Library lib,string manifest)
    {
        var m=SteamFiles.ReadKv(manifest);
        uint id=m["appid"].AsUnsignedInteger();
        string folder=m["installdir"].Value??"";
        if(id==0||folder.Length==0||folder.Contains('\\')||folder.Contains('/')||m["StateFlags"].AsUnsignedInteger()!=4)return null;
        PathRules.CheckRelative(folder);
        var g=new OtherGame(lib,id,Verified.Visible(m["name"].Value??folder,100),folder,m["buildid"].AsUnsignedInteger(),m["SizeOnDisk"].AsLong());
        if(!g.Manifest.Equals(manifest,StringComparison.OrdinalIgnoreCase)||!Directory.Exists(g.Root)||g.Unsupported)return null;
        PathRules.RequireNtfs(g.Root);
        return g;
    }
    internal static List<OtherGame> Find(IEnumerable<Library> libraries){
        var games=new List<OtherGame>();
        foreach(var lib in libraries){
            PathRules.CheckNoLinks(lib.Apps);
            foreach(string file in Directory.EnumerateFiles(lib.Apps,"appmanifest_*.acf")){
                try{
                    PathRules.CheckNoLinks(file);
                    if(Read(lib,file) is {} game)games.Add(game);
                }catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or FormatException or ArgumentException){}
            }
        }
        return games.OrderByDescending(g=>g.Size).ToList();
    }
    internal static AssetList Inspect(OtherGame game,Job job)
    {
        if(game.Unsupported||Read(game.Library,game.Manifest)!=game)throw new InvalidDataException(L.S("Проверь состояние игры в Steam."));
        var state=Journal.ReadPath(game.Log);
        int cluster=Storage.Cluster(game.Root),skipped=0;
        var entries=new List<Candidate>();var dirs=new Stack<string>();dirs.Push(game.Root);
        while(dirs.TryPop(out var path)){
            job.WaitAsync().GetAwaiter().GetResult();
            PathRules.CheckNoLinks(path);
            foreach(var info in new DirectoryInfo(path).EnumerateFileSystemInfos()){
                if((info.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline|FileAttributes.Encrypted))!=0){skipped++;continue;}
                if(info is DirectoryInfo child){if(!protect.Contains(child.Name)&&!child.Name.StartsWith('.'))dirs.Push(child.FullName);continue;}
                if(info is not FileInfo file)continue;
                string relative=Path.GetRelativePath(game.Root,file.FullName);
                if(!Eligible(relative,file.Length))continue;
                if((file.Attributes&(FileAttributes.Compressed|FileAttributes.SparseFile|FileAttributes.ReadOnly))!=0){skipped++;continue;}
                try{
                    PathRules.CheckRelative(relative);
                    long disk=Storage.Round(Storage.Allocated(file.FullName),cluster);
                    var mode=Storage.Mode(file.FullName);
                    Claim? own=null;
                    if(mode.HasValue&&state.TryGetValue(relative,out var claim)&&mode==claim.Mode){
                        using var input=SingleFile.OpenStable(file.FullName);
                        if(Storage.Identify(input.SafeFileHandle).Stamp==claim.Id)own=claim;
                    }
                    entries.Add(new(relative,file.Length,disk,mode,own));
                }catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or Win32Exception){skipped++;}
                if(job.Due)job.Report(new(L.S("Анализирую ресурсы Steam"),game.Name,Files:entries.Count));
            }
        }
        return new(game,entries,skipped);
    }
    static void RequireIdle(OtherGame game)
    {
        if(SteamFiles.Running("steam"))throw new IOException(L.S("Закрой игру и полностью выйди из Steam на время изменения ресурсов другой игры."));
        if(Read(game.Library,game.Manifest)!=game)throw new IOException(L.S("Steam изменил установку. Повтори анализ."));
        foreach(var dir in new[]{"downloading","temp"}){
            string path=Path.Combine(game.Library.Apps,dir,game.App.ToString());
            if(Directory.Exists(path)&&Directory.EnumerateFileSystemEntries(path).Any())throw new IOException(L.S("Обновление игры не завершено."));
        }
        foreach(var p in Process.GetProcesses()){
            using(p){
                string? exe=null;
                try{exe=p.MainModule?.FileName;}catch(Exception e)when(e is Win32Exception or InvalidOperationException or NotSupportedException){}
                if(exe?.StartsWith(game.Root+@"\",StringComparison.OrdinalIgnoreCase)==true)throw new IOException(L.S("Закрой игру перед обработкой."));
            }
        }
    }
    internal static Outcome Apply(AssetList data,PackMode mode,bool restore,Job job,Safety policy)
    {
        var game=data.App;RequireIdle(game);
        var list=data.Files.Where(x=>restore?x.Owner!=null:x.Packed==null).ToArray();
        if(list.Length==0)throw new InvalidDataException(L.S("Нет подходящих ресурсов."));
        int cluster=Storage.Cluster(game.Root);
        policy.Check(game.Root,(restore?data.Need:0)+list.Max(f=>f.Length)+(32L<<20));
        using var journal=new Journal(game.Log);
        long ready=0,total=list.Sum(x=>x.Length),saved=0;int done=0,skipped=0;
        var elapsed=Stopwatch.StartNew();
        foreach(var item in list){
            job.WaitAsync().GetAwaiter().GetResult();
            if(elapsed.ElapsedMilliseconds>3500){RequireIdle(game);elapsed.Restart();}
            string path=PathRules.FileUnder(game.Root,item.Relative);
            PathRules.CheckNoLinks(path);
            if(new FileInfo(path).Length!=item.Length)throw new IOException(L.S("Файл изменился. Повтори анализ."));
            try{
                var result=SingleFile.Apply(path,item.Relative,mode,restore,journal,item.Owner,policy,cluster,job.Token,libraryAsset:true);
                if(result.Changed){done++;saved+=result.Saved;}
            }catch(Exception e)when(e is Win32Exception or UnauthorizedAccessException){skipped++;}
            ready+=item.Length;
            if(job.Due)job.Report(new(restore?L.S("Снимаю сжатие"):L.S("Сжимаю ресурсы Steam"),Path.GetFileName(path),ready,total,saved,done));
        }
        return new(done,skipped,saved,Math.Max(0,game.Size-data.Saved-saved));
    }
}
internal record Dust(string Path,long Length,long Modified);
internal static class Cleanup
{
    internal static Dust[] Find(string root)
    {
        var items=new List<Dust>();
        foreach(var sub in new[]{"Logs","Crashes"}){
            var path=Path.Combine(GameSettings.Saved(root),sub);
            if(!Directory.Exists(path))continue;PathRules.CheckNoLinks(path);
            var opts=new EnumerationOptions {AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.Offline,IgnoreInaccessible=true,RecurseSubdirectories=true,MaxRecursionDepth=3};
            foreach(var file in new DirectoryInfo(path).EnumerateFiles("*",opts)){
                if(!new[]{".log",".dmp",".mdmp"}.Contains(file.Extension,StringComparer.OrdinalIgnoreCase)||file.LastWriteTimeUtc>=DateTime.UtcNow.AddDays(-14))continue;
                if(file.Attributes.HasFlag(FileAttributes.ReadOnly))continue;
                items.Add(new(file.FullName,file.Length,file.LastWriteTimeUtc.Ticks));
            }
        }
        return items.OrderByDescending(x=>x.Length).ToArray();
    }
    internal static int Recycle(string root,Dust[] request)
    {
        if(SteamFiles.GameActive())throw new IOException(L.S("Для очистки закрой игру и сервер."));
        var allowed=Find(root).ToHashSet();
        if(request.Length==0||request.Any(x=>!allowed.Contains(x)))throw new IOException(L.S("Набор старых журналов изменился. Повтори анализ."));
        int done=0;
        foreach(var item in request.Distinct()){
            PathRules.CheckNoLinks(item.Path);
            using(var file=SingleFile.OpenStable(item.Path)){
                if(file.Length!=item.Length||Storage.Identify(file.SafeFileHandle).Modified!=new DateTime(item.Modified,DateTimeKind.Utc).ToFileTimeUtc())throw new IOException(L.S("Журнал изменился."));
            }
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(item.Path,Microsoft.VisualBasic.FileIO.UIOption.AllDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin,Microsoft.VisualBasic.FileIO.UICancelOption.ThrowException);
            done++;
        }
        return done;
    }
}
