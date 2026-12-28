// Read-only v1.0 comparison functions. Shared types and native helpers are supplied by the updated app.
using System.IO;
using System.ComponentModel;
namespace ArkLite;
internal static class OriginalRules
{
    static readonly string[] Extensions={".uasset",".umap",".sm4",".sm5",".splt",".archive",".uexp",".ubulk",".locres",".pak",".tfc",".upk"};
    static readonly string[] MapMods={"TheCenter","Ragnarok","Valguero","CrystalIsles","LostIsland","FjordurOfficial","Fjordur","Aquatica"};
    static readonly string[] Forbidden={"Config","Saved","SaveGames","Binaries","BattlEye","Plugins","Logs","Crashes","Cache","Workshop"};
    internal static bool Eligible(string relative,long size)
    {
        if(size<16384 || size>=4L*Storage.GiB) return false;
        var p=relative.Replace('/','\\');
        if(!Extensions.Contains(Path.GetExtension(p),StringComparer.OrdinalIgnoreCase))return false;
        string[] parts=p.Split('\\');
        if(parts.Length<3 || parts.Any(x=>x.Length==0 || x is "." or ".." || Forbidden.Contains(x,StringComparer.OrdinalIgnoreCase)))return false;
        if(!(p.StartsWith(@"ShooterGame\Content\",StringComparison.OrdinalIgnoreCase)
            ||p.StartsWith(@"ShooterGame\SeekFreeContent\",StringComparison.OrdinalIgnoreCase)
            ||p.StartsWith(@"Engine\Content\",StringComparison.OrdinalIgnoreCase)))return false;
        for(int n=2;n<parts.Length;n++)
            if(parts[n].Equals("Mods",StringComparison.OrdinalIgnoreCase) &&
                (n+1>=parts.Length||!MapMods.Contains(parts[n+1],StringComparer.OrdinalIgnoreCase)))return false;
        return !p.Contains(':');
    }
}
internal static class OriginalScanner
{
    private const FileAttributes Excluded=FileAttributes.ReparsePoint|FileAttributes.Encrypted|FileAttributes.SparseFile|FileAttributes.Compressed|FileAttributes.ReadOnly|FileAttributes.Offline;
    internal static Scan Analyze(Installed active,Job job)
    {
        if(!active.Complete||!active.Branch.HasValue)throw new IOException("Сначала заверши установку поддерживаемой версии в Steam.");
        var lib=active.Lib;
        PathRules.RequireNtfs(lib.Game);
        var claims=Journal.Read(lib);
        int cluster=Storage.Cluster(lib.Game),missed=0;
        var list=new List<Candidate>(85000);
        job.Report(new("Проверяю файлы","Подсчёт места на диске"),true);
        long seen=0;
        int count=0;
        foreach(string relativeRoot in new[]{@"ShooterGame\Content",@"ShooterGame\SeekFreeContent",@"Engine\Content"}){
            string folder=Path.Combine(lib.Game,relativeRoot);
            if(!Directory.Exists(folder))continue;
            PathRules.CheckNoLinks(folder);
            var dirs=new Stack<DirectoryInfo>();
            dirs.Push(new DirectoryInfo(folder));
            while(dirs.TryPop(out DirectoryInfo? dir)){
                job.WaitAsync().GetAwaiter().GetResult();
                if((dir.Attributes&FileAttributes.ReparsePoint)!=0){missed++;continue;}
                FileSystemInfo[] group;
                try{group=dir.GetFileSystemInfos();}
                catch(Exception e)when(e is IOException or UnauthorizedAccessException){missed++;continue;}
                foreach(var item in group) {
                    if((count++&63)==0)job.WaitAsync().GetAwaiter().GetResult();
                    if((item.Attributes&FileAttributes.ReparsePoint)!=0){missed++;continue;}
                    if(item is DirectoryInfo sub){
                        if(sub.Name.Equals("Saved",StringComparison.OrdinalIgnoreCase)||sub.Name.Equals("Config",StringComparison.OrdinalIgnoreCase)||
                            sub.Parent?.Name.Equals("Mods",StringComparison.OrdinalIgnoreCase)==true&&ulong.TryParse(sub.Name,out _))continue;
                        dirs.Push(sub);continue;
                    }
                    var data=(FileInfo)item;
                    string rel=Path.GetRelativePath(lib.Game,item.FullName);
                    if(!OriginalRules.Eligible(rel,data.Length))continue;
                    seen+=data.Length;
                    if((data.Attributes&Excluded)!=0){missed++;continue;}
                    try{
                        long disk=Storage.Round(Storage.Allocated(item.FullName),cluster);
                        var mode=disk<data.Length||claims.ContainsKey(rel)?Storage.Mode(item.FullName):null;
                        Claim? owner=null;
                        if(mode.HasValue && claims.TryGetValue(rel,out var claim)&&mode==claim.Mode){
                            using var verified=SingleFile.OpenStable(item.FullName);
                            if(Storage.Identify(verified.SafeFileHandle).Stamp==claim.Id)owner=claim;
                        }
                        list.Add(new(rel,data.Length,disk,mode,owner));
                    }catch(Exception e)when(e is IOException or UnauthorizedAccessException or Win32Exception){missed++;}
                    if((list.Count&63)==0)job.Report(new("Проверяю файлы",$"Проверено ресурсов  ·  {list.Count:N0}",seen,active.Raw));
                }
            }
        }
        return new(active,list,missed);
    }
}
