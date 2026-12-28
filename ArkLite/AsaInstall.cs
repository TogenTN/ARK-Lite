namespace ArkLite;

internal sealed record AsaDepot(uint Id,ulong Manifest,long Size,uint Dlc)
{
    // Only known map depots tied to a Steam DLC are offered as optional.
    internal string? Map => Dlc==Id ? Id switch{
        2827030=>"The Center",2849450=>"Scorched Earth",3059650=>"Aberration",
        3349320=>"Extinction",3483400=>"Astraeos",3675020=>"Ragnarok",
        3583650=>"Lost Colony",3982310=>"Valguero",4558470=>"Genesis Part 1",
        4558490=>"Dragontopia",_=>null
    }:null;
}

internal sealed record AsaInstall(Library Lib,uint Build,uint State,long Size,long Download,long Stage,
    long Staged,AsaDepot[] Depots,uint Target,bool Present)
{
    internal const uint Id=2399830,Base=2399831;
    internal const string Folder="ARK Survival Ascended",ManifestFile="appmanifest_2399830.acf";
    internal const string Packages=@"ShooterGame\Content\Paks";
    internal string Root=>Path.Combine(Lib.Apps,"common",Folder);
    internal string Paks=>Path.Combine(Root,Packages);
    internal string Log=>Path.Combine(Lib.Apps,"ArkLite-2399830","compression-v1.tsv");
    internal bool Ready=>Present&&Build>0&&State==4&&(Target==0||Target==Build)
        &&Stage==Staged&&Depots.Any(d=>d.Id==Base&&d.Manifest>0)&&Size>0;
    internal string Mark=>$"{Build}/{Target}/{State}/{Size}/{Stage}/{Staged}/"+string.Join(',',Depots.OrderBy(x=>x.Id).Select(x=>$"{x.Id}:{x.Manifest}:{x.Size}:{x.Dlc}"));
    internal static AsaInstall? Find(IEnumerable<Library> libs)
    {
        var list=new List<AsaInstall>();
        foreach(var lib in libs){
            if(!File.Exists(Path.Combine(lib.Apps,ManifestFile)))continue;
            if(Read(lib) is {} item)list.Add(item);
        }
        return list.OrderByDescending(item=>item.Ready).ThenByDescending(item=>item.Present).FirstOrDefault();
    }
    internal static AsaInstall? Read(Library lib)
    {
        string path=Path.Combine(lib.Apps,ManifestFile);
        PathRules.CheckNoLinks(path);
        if(!File.Exists(path))return null;
        var kv=SteamFiles.ReadKv(path);
        if(kv["appid"].AsUnsignedInteger()!=Id||!string.Equals(kv["installdir"].Value,Folder,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(L.S("Проверь установку Ascended в Steam."));
        var depots=new List<AsaDepot>();
        foreach(var child in kv["InstalledDepots"].Children){
            long size=child["size"].AsLong();
            if(!uint.TryParse(child.Name,out var id)||id==0||depots.Count>=256||depots.Any(d=>d.Id==id)
                ||size<0||size>16_000_000_000_000L)throw new InvalidDataException(L.S("Проверь установку Ascended в Steam."));
            depots.Add(new(id,child["manifest"].AsUnsignedLong(),size,child["dlcappid"].AsUnsignedInteger()));
        }
        var root=Path.Combine(lib.Apps,"common",Folder);
        var exe=Path.Combine(root,@"ShooterGame\Binaries\Win64\ArkAscended.exe");
        string paks=Path.Combine(root,Packages);
        PathRules.CheckNoLinks(exe);PathRules.CheckNoLinks(paks);
        long Bytes(string field)=>Math.Clamp(kv[field].AsLong(),0,16_000_000_000_000L);
        return new(lib,kv["buildid"].AsUnsignedInteger(),kv["StateFlags"].AsUnsignedInteger(),Bytes("SizeOnDisk"),
            Bytes("BytesToDownload"),Bytes("BytesToStage"),Bytes("BytesStaged"),depots.ToArray(),kv["TargetBuildID"].AsUnsignedInteger(),
            File.Exists(exe)&&Directory.Exists(paks));
    }
    internal static bool Active()=>SteamFiles.Running("ArkAscended")||SteamFiles.Running("ArkAscended_BE")
        ||SteamFiles.Running("ArkAscendedServer")||SteamFiles.Running("ArkAscendedServer_BE");
    internal static bool HasTransfer(Library lib)
    {
        foreach(string sub in new[]{"downloading","temp"}){
            var path=Path.Combine(lib.Apps,sub,"2399830");
            PathRules.CheckNoLinks(path);
            if(File.Exists(path)||Directory.Exists(path)&&Directory.EnumerateFileSystemEntries(path).Any())return true;
        }
        return false;
    }
    internal void CheckIdle(IEnumerable<Library> libraries)
    {
        PathRules.RequireNtfs(Paks);
        if(Active())throw new IOException(L.S("Закрой ARK и локальный сервер на время сжатия."));
        if(!Ready||Read(Lib) is not {Ready:true} current||current.Mark!=Mark||HasTransfer(Lib)
            ||libraries.Any(l=>!l.Root.Equals(Lib.Root,StringComparison.OrdinalIgnoreCase)&&(HasTransfer(l)||File.Exists(Path.Combine(l.Apps,ManifestFile)))))
            throw new IOException(L.S("Steam изменил состояние установки. Дождись завершения обновления и продолжи."));
    }
}

internal sealed record AsaPart(AsaDepot Depot,long? Changed,int Files);
internal sealed record AsaPackage(string Name,long Length,byte[] Hash);
internal sealed record AsaPreview(long Space,long? LessWork,long? WorkAfter,int Count);
internal sealed record AsaReport(AsaInstall Game,AsaPart[] Parts,AsaPackage[] Packages)
{
    internal AsaPart[] Maps=>Parts.Where(x=>x.Depot.Map!=null).OrderByDescending(x=>x.Depot.Size).ToArray();
    internal long? Changed=>Parts.Length>0&&Parts.All(x=>x.Changed.HasValue)?Parts.Sum(x=>x.Changed!.Value):null;
    internal AsaPreview Plan(HashSet<uint> disabled)
    {
        var rows=Maps.Where(x=>disabled.Contains(x.Depot.Id)).ToArray();
        long? cut=rows.All(x=>x.Changed.HasValue)?rows.Sum(x=>x.Changed!.Value):null;
        return new(rows.Sum(x=>x.Depot.Size),cut,Changed-cut,rows.Length);
    }
    // Minimise the number of maps, then the surplus. No write to Steam.
    internal HashSet<uint> Suggest(long need)
    {
        var maps=Maps;
        var best=new HashSet<uint>();
        if(need<=0)return best;
        if(maps.Sum(x=>x.Depot.Size)<need)return maps.Select(x=>x.Depot.Id).ToHashSet();
        long min=long.MaxValue;
        for(int mask=1;mask<(1<<maps.Length);mask++){
            int count=int.PopCount(mask);
            if(best.Count>0&&count>best.Count)continue;
            long sum=0;
            for(int i=0;i<maps.Length;i++)if((mask&(1<<i))!=0)sum+=maps[i].Depot.Size;
            if(sum>=need&&(best.Count==0||count<best.Count||sum<min)){
                min=sum;best=maps.Where((_,i)=>(mask&(1<<i))!=0).Select(x=>x.Depot.Id).ToHashSet();
            }
        }
        return best;
    }
}
