using System.Net;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace ArkLite;

internal record World(string Code,uint Depot,string Label);
internal static class Worlds
{
    internal static readonly World[] All=[
        new("TheIsland",346111,"The Island"),new("Ragnarok",375354,"Ragnarok"),
        new("TheCenter",346114,"The Center"),new("Valguero_P",473854,"Valguero"),
        new("CrystalIsles",1318685,"Crystal Isles"),new("LostIsland",1691801,"Lost Island"),
        new("Fjordur",1887561,"Fjordur"),new("ScorchedEarth_P",375351,"Scorched Earth"),
        new("Aberration_P",375357,"Aberration"),new("Extinction",473851,"Extinction"),
        new("Genesis",473857,"Genesis 1"),new("Gen2",473857,"Genesis 2"),new("Aquatica",3537070,"Aquatica")];
    internal static World? Find(string? code)=>All.FirstOrDefault(w=>string.Equals(code,w.Code,StringComparison.OrdinalIgnoreCase)||string.Equals(code,w.Label,StringComparison.OrdinalIgnoreCase));
    internal static World Get(string code)=>Find(code)??throw new InvalidDataException(L.S("Карта не входит в список поддерживаемых карт ARK."));
    internal static int Index(uint depot)=>Array.FindIndex(Catalog.Packs,x=>x.Depot==depot);
    internal static string[] Slots(string code)=>code switch{"TheIsland"=>["SavedArks","SavedArksLocal"],_=>["SavedArks",code+"SavedArksLocal"]};
}
internal static class Verified
{
    internal static string Folder(string name)
    {
        if(string.IsNullOrWhiteSpace(name)||name.Length>100||name.Contains('\\')||name.Contains('/')||
           !Regex.IsMatch(name,@"\A[\p{L}0-9_ .()\-]+\z")||name.Trim()!=name)
            throw new InvalidDataException(L.S("Проверь имя папки. Путь и служебные символы не допускаются."));
        PathRules.CheckRelative(name);return name;
    }
    internal static int Port(string? value,bool game=false)
    {
        if(!int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out var port)||port<1||port>(game?65534:65535))
            throw new InvalidDataException(L.S("Порт должен быть числом от 1 до 65535. Игровой порт также резервирует следующий."));
        return port;
    }
    internal static string Host(string? host,bool optional=false)
    {
        host=(host??"").Trim();
        if(optional&&host=="")return "";
        if(host.Length is 0 or >253||!Regex.IsMatch(host,@"\A[a-zA-Z0-9.\-]+\z")||host.Split('.').Any(s=>s.Length is 0 or >63||s[0]=='-'||s[^1]=='-'))
            throw new InvalidDataException(L.S("Укажи адрес сервера в формате IPv4 или DNS. Порты вводятся отдельно."));
        if(IPAddress.TryParse(host,out var ip)){
            if(ip.ToString()!=host||ip.GetAddressBytes()[0] is 0 or >=224)
                throw new InvalidDataException(L.S("Недопустимый адрес сервера."));
        }else if(!host.Any(char.IsAsciiLetter))throw new InvalidDataException(L.S("Проверь IP-адрес сервера."));
        return host.ToLowerInvariant();
    }
    internal static string Label(string? name)
    {
        name=name?.Trim()??"";
        if(name.Length is <1 or >60||!Regex.IsMatch(name,@"\A[\p{L}\p{N} ._\[\]()+\-]+\z"))
            throw new InvalidDataException(L.S("Для названия используй до 60 букв, цифры, пробелы, скобки или дефис."));
        return name;
    }
    internal static ulong[] Mods(string? value)
    {
        var parts=(value??"").Split([',',';',' ','\t','\r','\n'],StringSplitOptions.RemoveEmptyEntries);
        if(parts.Length>200)throw new InvalidDataException(L.S("Слишком много модов. Поддерживается до 200 ID."));
        var result=new List<ulong>();
        foreach(var part in parts){
            if(part.Any(c=>!char.IsAsciiDigit(c))||!ulong.TryParse(part,NumberStyles.None,CultureInfo.InvariantCulture,out var id)||id is 0 or >9999999999999999999UL)
                throw new InvalidDataException(L.S("Укажи числовые ID модов через запятую."));
            if(!result.Contains(id))result.Add(id);
        }
        return result.ToArray();
    }
    internal static string Visible(string? s,int max=90)
        =>new((s??"").Where(c=>!char.IsControl(c)&&char.GetUnicodeCategory(c)!=UnicodeCategory.Format).Take(max).ToArray());
    internal static string SmallText(string path,int max=1024*1024)
    {
        PathRules.CheckNoLinks(path);
        using var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        if(f.Length>max)throw new InvalidDataException(L.S("Файл слишком большой."));
        byte[] data=new byte[f.Length];f.ReadExactly(data);
        return Encoding.UTF8.GetString(data).TrimStart('\uFEFF');
    }
}
internal static class LocalStore
{
    internal static readonly JsonSerializerOptions Json=new(){WriteIndented=true,MaxDepth=18,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,AllowDuplicateProperties=false};
    internal static string Folder=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ArkLite");
    internal static void Write(string path,ReadOnlySpan<byte> bytes,bool replace)
    {
        PathRules.CheckNoLinks(path);
        var folder=Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(folder);
        string tmp=Path.Combine(folder,"arklite-"+Guid.NewGuid().ToString("N")+".tmp");
        using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            Storage.EnsureLocation(f.SafeFileHandle,tmp);f.Write(bytes);f.Flush(true);
        }
        File.Move(tmp,path,replace);
    }
    internal static void Save<T>(string path,T value,bool replace=true)=>Write(path,JsonSerializer.SerializeToUtf8Bytes(value,Json),replace);
    internal static T Read<T>(string path,int max=1024*1024) where T:class
    {
        try{return JsonSerializer.Deserialize<T>(Verified.SmallText(path,max),Json)??throw new JsonException();}
        catch(JsonException){throw new InvalidDataException(L.S("Не удалось прочитать данные ARK Lite. Проверь формат и версию файла."));}
    }
}
// The exchange object is deliberately independent of server settings, paths, command lines and RCON.
internal sealed record Together(int Format,uint App,string Name,string Address,int GamePort,int QueryPort,
    string Map,string Branch,string Version,uint Build,ulong[] Mods)
{
    [JsonIgnore]internal World World=>Worlds.Get(Map);
    [JsonIgnore]internal Branch Track=>Branch=="preaquatica"?ArkLite.Branch.PreAquatica:ArkLite.Branch.Public;
    [JsonIgnore]internal string AddressKey=>Address+":"+QueryPort;
    internal Together Checked(bool local=false)
    {
        if(Format!=1||App!=Catalog.App||Branch is not ("public" or "preaquatica")||Version==null||Version.Length>22||
           !Regex.IsMatch(Version,@"\A(?:\d{1,8}(?:\.\d{1,8})?)?\z")||
           Mods==null||Mods.Length>200||Mods.Distinct().Count()!=Mods.Length||!Catalog.ById(World.Depot).Supports(Track))
            throw new InvalidDataException(L.S("Проверь версию профиля, ветку игры, карту и список модов."));
        Verified.Port(GamePort.ToString(),true);Verified.Port(QueryPort.ToString());
        if(QueryPort==GamePort||QueryPort==GamePort+1)throw new InvalidDataException(L.S("Порт запроса должен отличаться от двух игровых портов."));
        return this with{Name=Verified.Label(Name),Address=Verified.Host(Address,local),Map=World.Code,Mods=Verified.Mods(string.Join(",",Mods))};
    }
    internal static Together Create(string address="")=>new(1,Catalog.App,L.S("Мой сервер"),address,7777,27015,"TheIsland","preaquatica","358.25",0,[]);
    internal Selection Required(PackMode m)=>new(Track,m,new[]{Catalog.Base,World.Depot}.Distinct().ToArray());
    internal void Export(string file){
        if(!file.EndsWith(".arklite",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException(L.S("Выбери расширение .arklite."));
        LocalStore.Save(file,Checked());
    }
    internal static Together Import(string file)=>LocalStore.Read<Together>(file,65536).Checked();
}
internal sealed record MatchReport(bool Installed,bool VersionOk,bool MapOk,ulong[] Missing,bool OrderOk)
{
    internal bool Ready=>Installed&&VersionOk&&MapOk&&Missing.Length==0&&OrderOk;
    internal static MatchReport Compare(Together p,Installed? app,IEnumerable<ulong> local,IEnumerable<ulong>? observed=null,bool? complete=null)
    {
        bool present=app!=null&&(complete??app.Complete);
        bool track=present&&app!.Branch==p.Track&&(p.Build==0||app.Build==p.Build)&&
            (string.IsNullOrEmpty(p.Version)||app.Version==p.Version);
        bool map=present&&app!.Depots.ContainsKey(p.World.Depot);
        var missing=p.Mods.Except(local).ToArray();
        bool order=observed==null||observed.SequenceEqual(p.Mods);
        return new(present,track,map,missing,order);
    }
}
internal sealed record Rates(decimal Xp=1,decimal Tame=1,decimal Harvest=1,decimal Hatch=1,decimal Mature=1,decimal Mating=1)
{
    internal decimal[] Values()=>[Xp,Tame,Harvest,Hatch,Mature,Mating];
    internal static readonly string[] Keys=["XPMultiplier","TamingSpeedMultiplier","HarvestAmountMultiplier","EggHatchSpeedMultiplier","BabyMatureSpeedMultiplier","MatingIntervalMultiplier"];
    internal static string[] Titles=>[L.S("Опыт"),L.S("Приручение"),L.S("Сбор ресурсов"),L.S("Инкубация"),L.S("Взросление"),L.S("Интервал спаривания")];
    internal static decimal Parse(string text)
    {
        if(!decimal.TryParse(text.Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var n)||n<.000001m||n>10000m)
            throw new InvalidDataException(L.S("Множитель должен быть от 0,000001 до 10 000."));
        return n;
    }
    internal static Rates From(IEnumerable<string> values){
        var v=values.Select(Parse).ToArray();if(v.Length!=6)throw new InvalidDataException();
        return new(v[0],v[1],v[2],v[3],v[4],v[5]);
    }
}
internal sealed record ServerPlan(Together Info,string Save,int Slots,int ConsolePort,bool NoBE,Rates Rates,
    string[] Flags,bool HasSensitive=false,bool Incomplete=false,bool RequiresJoinSecret=false,bool RatesUnconfirmed=false,
    Dictionary<string,decimal>? Tweaks=null,bool? SinglePlayer=null)
{
    internal static readonly string[] Kept=["AlwaysAllowStructurePickup","EnableCryopodNerf","CryopodNerfDuration","CryopodNerfDamageMult","CryopodNerfIncomingDamageMultPercent","AllowFlyerCarryPvE","OverrideOfficialDifficulty","ServerPVE","AllowThirdPersonPlayer","ShowMapPlayerLocation","DifficultyOffset"];
    internal static ServerPlan Default=>new(Together.Create(),"SavedArks",10,27020,false,new(),[]);
    internal ServerPlan Checked()
    {
        var p=Info?.Checked(true)??throw new InvalidDataException();
        if(Slots is <1 or >250||ConsolePort<1||ConsolePort>65535||ConsolePort==p.GamePort||ConsolePort==p.GamePort+1||ConsolePort==p.QueryPort)
            throw new InvalidDataException(L.S("Проверь число мест от 1 до 250 и отдельный порт RCON."));
        if(Rates==null||Rates.Values().Any(n=>n is <.000001m or >10000m)||Flags==null||Flags.Length>Kept.Length||
           Flags.Any(x=>x==null||!Kept.Contains(x.Split('=')[0],StringComparer.OrdinalIgnoreCase)||!Regex.IsMatch(x,@"\A[A-Za-z]+=(?:true|false|[0-9]{1,6}(?:\.[0-9]{1,6})?)\z",RegexOptions.IgnoreCase)))
            throw new InvalidDataException(L.S("Некорректные настройки сервера."));
        WorldRates.Check(Tweaks);
        string folder=Verified.Folder(Save);
        if(!Recovery.WorldFolder(folder)||folder.Contains(' ')||folder.EndsWith("SavedArksLocal",StringComparison.OrdinalIgnoreCase)||
            folder.Equals("LocalProfiles",StringComparison.OrdinalIgnoreCase)||folder.Equals("Clusters",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(L.S("Укажи отдельную папку серверного мира без пробелов. Папки одиночной игры и профилей недоступны."));
        return this with {Info=p,Save=folder};
    }
    internal string[] Arguments()
    {
        var p=Checked().Info;
        string extra=Save.Equals("SavedArks",StringComparison.OrdinalIgnoreCase)?"":"?AltSaveDirectoryName="+Save;
        if(Flags.Length!=0)extra+="?"+string.Join('?',Flags);
        string mods=p.Mods.Length>0?"?GameModIds="+string.Join(',',p.Mods):"";
        string map=$"{p.Map}?listen?SessionName={p.Name}?Port={p.GamePort}?QueryPort={p.QueryPort}?MaxPlayers={Slots}{extra}{mods}";
        return NoBE?[map,"-server","-log","-NoBattlEye"]:[map,"-server","-log"];
    }
}
