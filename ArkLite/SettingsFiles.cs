using System.Text.RegularExpressions;
namespace ArkLite;

internal record IniEdit(string Section,string Key,string? Value);
internal sealed class IniDoc
{
    readonly string path;
    readonly Encoding coding;
    readonly byte[] original;
    readonly bool existed;
    readonly string nl;
    readonly int prefix;
    readonly List<string> lines;
    internal IniDoc(string file)
    {
        path=file;PathRules.CheckNoLinks(file);existed=File.Exists(file);
        if(existed){
            using var s=SingleFile.OpenStable(file);
            if(s.Length>16*1024*1024)throw new IOException(L.S("Слишком большой INI-файл."));
            original=new byte[s.Length];s.ReadExactly(original);
        }else original=[];
        coding=new UTF8Encoding(false,true);
        if(original.AsSpan().StartsWith(Encoding.Unicode.Preamble)){coding=Encoding.Unicode;prefix=2;}
        else if(original.AsSpan().StartsWith(Encoding.BigEndianUnicode.Preamble)){coding=Encoding.BigEndianUnicode;prefix=2;}
        else if(original.AsSpan().StartsWith(Encoding.UTF8.Preamble))prefix=3;
        string text;
        try{text=coding.GetString(original,prefix,original.Length-prefix);}
        catch(DecoderFallbackException){coding=Encoding.Latin1;text=coding.GetString(original);}
        if(text.Contains('\0'))throw new InvalidDataException(L.S("Неизвестная кодировка INI."));
        nl=text.Contains('\n')&&!text.Contains("\r\n")?"\n":"\r\n";
        lines=text.Replace("\r\n","\n").Split('\n').ToList();
    }
    static bool Eq(string a,string b)=>a.Equals(b,StringComparison.OrdinalIgnoreCase);
    static string? Header(string s)
    {
        s=s.Trim();int end=s.IndexOf(']');
        return s.StartsWith('[')&&end>0?s[1..end].Trim():null;
    }
    static bool Entry(string text,string key)=>text.IndexOf('=') is int i&&i>0&&Eq(text[..i].Trim(),key);
    internal string? Get(string section,string key)
    {
        string? last=null;bool inside=false;
        foreach(string l in lines){
            if(Header(l) is string h){inside=Eq(h,section);continue;}
            if(inside&&Entry(l,key))last=l[(l.IndexOf('=')+1)..].Trim();
        }
        return last;
    }
    internal void Change(IniEdit edit)
    {
        if(!Regex.IsMatch(edit.Section,@"\A[A-Za-z0-9_/.]+\z")||!Regex.IsMatch(edit.Key,@"\A[A-Za-z0-9_.]+(?:\[[0-9]{1,2}\])?\z")||edit.Value?.Any(char.IsControl)==true)
            throw new InvalidDataException(L.S("Ошибка параметра INI."));
        bool inside=false,found=false;int insert=-1;
        for(int i=0;i<lines.Count;i++){
            if(Header(lines[i]) is string h){
                inside=Eq(h,edit.Section);
                if(inside)insert=i+1;
                continue;
            }
            if(!inside)continue;
            if(Entry(lines[i],edit.Key)){
                found=true;
                if(edit.Value==null){lines.RemoveAt(i--);continue;}
                lines[i]=edit.Key+"="+edit.Value;
            }
            if(!string.IsNullOrWhiteSpace(lines[i]))insert=i+1;
        }
        if(found||edit.Value==null)return;
        if(insert<0){if(lines[^1]!="")lines.Add("");lines.Add("["+edit.Section+"]");insert=lines.Count;}
        lines.Insert(insert,edit.Key+"="+edit.Value);
        if(lines[^1]!="")lines.Add("");
    }
    internal byte[] Serialize()
    {
        string text=string.Join(nl,lines);
        byte[] after=coding.GetBytes(text);
        if(coding.GetString(after)!=text)throw new IOException(L.S("Символы не поддерживаются кодировкой INI."));
        return [..original.AsSpan(0,prefix),..after];
    }
    internal void Check()
    {
        PathRules.CheckNoLinks(path);
        if(existed!=File.Exists(path))throw new IOException(L.S("INI изменился. Повтори настройку."));
        if(existed){
            using var f=SingleFile.OpenStable(path);
            if(f.Length!=original.Length||!SHA256.HashData(f).AsSpan().SequenceEqual(SHA256.HashData(original)))
                throw new IOException(L.S("INI изменился. Повтори настройку."));
        }
    }
    internal static void Commit(string label,params IniDoc[] docs)
    {
        foreach(var d in docs)d.Check();
        var changed=new List<(IniDoc doc,string? backup)>();
        string id=DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")[..6];
        try{
            foreach(var doc in docs){
                var bytes=doc.Serialize();
                if(bytes.AsSpan().SequenceEqual(doc.original))continue;
                doc.Check();
                string? backup=null;
                if(doc.existed){
                    backup=doc.path+".arklite-"+label+"-"+id+".bak";
                    File.Copy(doc.path,backup,false);
                }
                doc.Check();
                if(doc.existed){
                    var tmp=doc.path+"."+Guid.NewGuid().ToString("N")+".tmp";
                    LocalStore.Write(tmp,bytes,false);
                    File.Replace(tmp,doc.path,null,false);
                }else LocalStore.Write(doc.path,bytes,false);
                changed.Add((doc,backup));
                if(!SHA256.HashData(File.ReadAllBytes(doc.path)).AsSpan().SequenceEqual(SHA256.HashData(bytes)))
                    throw new IOException(L.S("Ошибка проверки записи INI."));
            }
        }catch{
            foreach(var (doc,bk) in changed.AsEnumerable().Reverse()){
                if(!File.ReadAllBytes(doc.path).AsSpan().SequenceEqual(doc.Serialize()))continue;
                if(bk!=null)File.Replace(bk,doc.path,null,false);
                else File.Move(doc.path,doc.path+".arklite-aborted-"+id);
            }
            throw;
        }
    }
}
internal static class GameSettings
{
    internal const string ServerSection="ServerSettings",ModeSection="/script/shootergame.shootergamemode";
    internal static string Saved(string root)=>Path.Combine(root,"ShooterGame","Saved");
    internal static string Config(string root,bool server)=>Path.Combine(Saved(root),"Config",server?"WindowsServer":"WindowsNoEditor");
    internal static string UserFile(string root,bool server)=>Path.Combine(Config(root,server),"GameUserSettings.ini");
    internal static string ServerFile(string root)=>Path.Combine(Config(root,true),"Game.ini");
    internal static string Exe(string root)=>Path.Combine(root,@"ShooterGame\Binaries\Win64\ShooterGameServer.exe");
    internal static ServerPlan FromGame(string root,Installed? app)
    {
        var g=new IniDoc(UserFile(root,true));var m=new IniDoc(ServerFile(root));
        string[] values=Rates.Keys.Select((key,i)=>(i<3?g:m).Get(i<3?ServerSection:ModeSection,key)??"1").ToArray();
        bool unconfirmed=false;
        for(int i=0;i<values.Length;i++){
            try{Rates.Parse(values[i]);}
            catch(InvalidDataException){values[i]="1";unconfirmed=true;}
        }
        Rates rates=Rates.From(values);
        string v=app?.Version is {Length:>0}?app.Version:"";
        string versionFile=Path.Combine(root,"version.txt");
        if(File.Exists(versionFile)){
            var ver=Verified.SmallText(versionFile,128).Trim();
            if(Regex.IsMatch(ver,@"^\d{1,8}(?:\.\d{1,8})?$"))v=ver;
        }
        string branch=app?.Branch?.Id()??(v.StartsWith("358.")?"preaquatica":"public");
        string? active=g.Get(ServerSection,"ActiveMods");
        var p=Together.Create() with{Version=v,Build=app?.Build??0,Branch=branch,Mods=active=="0"?[]:Verified.Mods(active)};
        if(int.TryParse(g.Get(ServerSection,"RCONPort"),out int port)&&port>0&&port<=65535){}
        else port=27020;
        bool? single=bool.TryParse(m.Get(ModeSection,"bUseSingleplayerSettings"),out bool opt)?opt:null;
        return ServerPlan.Default with{Info=p,Rates=rates,ConsolePort=port,RatesUnconfirmed=unconfirmed,
            Tweaks=WorldRates.Load(g,m),SinglePlayer=single};
    }
    internal static bool RconOn(string root)=>string.Equals(new IniDoc(UserFile(root,true)).Get(ServerSection,"RCONEnabled"),"True",StringComparison.OrdinalIgnoreCase);
    internal static bool JoinConfigured(string root)=>!string.IsNullOrWhiteSpace(new IniDoc(UserFile(root,true)).Get(ServerSection,"ServerPassword"));
    internal static void Security(string root,string admin,string player,bool rcon,int port)
    {
        if(SteamFiles.Running("ShooterGameServer"))throw new IOException(L.S("Сначала останови выделенный сервер."));
        var g=new IniDoc(UserFile(root,true));
        foreach(string value in new[]{admin,player})if(value.Length!=0&&(value.Length<8||value.Length>64||!Regex.IsMatch(value,@"\A[A-Za-z0-9!@#$%_+.~\-]+\z")))
            throw new InvalidDataException(L.S("Укажи от 8 до 64 латинских букв, цифр или знаков ! @ # $ % _ + . ~ -"));
        if(admin.Length>0)g.Change(new(ServerSection,"ServerAdminPassword",admin));
        if(player.Length>0)g.Change(new(ServerSection,"ServerPassword",player));
        if(rcon&&string.IsNullOrWhiteSpace(g.Get(ServerSection,"ServerAdminPassword")))
            throw new InvalidDataException(L.S("Для RCON задай пароль администратора."));
        g.Change(new(ServerSection,"RCONEnabled",rcon?"True":"False"));g.Change(new(ServerSection,"RCONPort",Verified.Port(port.ToString()).ToString()));
        IniDoc.Commit("security",g);
    }
    internal static bool AdminConfigured(string root)=>!string.IsNullOrWhiteSpace(new IniDoc(UserFile(root,true)).Get(ServerSection,"ServerAdminPassword"));
    internal static void WriteServer(string root,ServerPlan plan,bool? enableConsole=null)
    {
        if(SteamFiles.Running("ShooterGameServer"))throw new IOException(L.S("Сначала останови выделенный сервер."));
        plan.Checked();
        if(plan.RatesUnconfirmed)throw new InvalidDataException(L.S("Проверь и сохрани рейты. В INI есть неподдерживаемые значения."));
        var g=new IniDoc(UserFile(root,true));var m=new IniDoc(ServerFile(root));
        var rates=plan.Rates.Values();
        for(int i=0;i<rates.Length;i++){
            (i<3?g:m).Change(new(i<3?ServerSection:ModeSection,Rates.Keys[i],rates[i].ToString("0.######",CultureInfo.InvariantCulture)));
        }
        WorldRates.Write(g,m,plan);
        g.Change(new(ServerSection,"ActiveMods",string.Join(',',plan.Info.Mods)));
        if(enableConsole.HasValue){
            if(enableConsole.Value&&!AdminConfigured(root))throw new InvalidDataException(L.S("Сначала задай ServerAdminPassword локально в GameUserSettings.ini сервера."));
            g.Change(new(ServerSection,"RCONEnabled",enableConsole.Value?"True":"False"));
        }
        if(enableConsole==true||enableConsole==null&&RconOn(root))g.Change(new(ServerSection,"RCONPort",plan.ConsolePort.ToString()));
        IniDoc.Commit("server",g,m);
    }
}
internal static class BatReader
{
    const RegexOptions Opt=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    static readonly Regex Run=new(@"(?:^|[\\\s""])ShooterGameServer(?:\.exe)?""?\s+""?(?<world>[A-Za-z0-9_]+)(?:\?|[\s""]|$)",Opt,TimeSpan.FromSeconds(1));
    internal static ServerPlan Read(string name,ServerPlan basic)=>Parse(Verified.SmallText(name,262144),basic);
    internal static ServerPlan Parse(string text,ServerPlan basic)
    {
        if(text.Length>262144)throw new InvalidDataException(L.S("Батник слишком большой."));
        string? target=null;World? map=null;
        var variables=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        text=Regex.Replace(text,@"\^\s*\r?\n"," ");
        foreach(string l in text.Split('\n')){
            var line=l.Trim().TrimStart('@');
            if(line.StartsWith("rem ",StringComparison.OrdinalIgnoreCase)||line.StartsWith("::")||line.StartsWith("echo ",StringComparison.OrdinalIgnoreCase))continue;
            var set=Regex.Match(line,@"^set\s+""?([a-z0-9_]{1,50})=([a-z0-9_.\-]{1,90})""?$",Opt);
            if(set.Success){if(!Regex.IsMatch(set.Groups[1].Value,"pass|admin|key|token|secret",Opt))variables[set.Groups[1].Value]=set.Groups[2].Value;continue;}
            var longSet=Regex.Match(line,@"^set\s+""?(EXE|MAP)=(.{1,4096})$",Opt);
            if(longSet.Success){
                var val=longSet.Groups[2].Value.TrimEnd('"');
                if(longSet.Groups[1].Value.Equals("EXE",StringComparison.OrdinalIgnoreCase)&&val.EndsWith("ShooterGameServer.exe",StringComparison.OrdinalIgnoreCase))
                    variables["EXE"]="ShooterGameServer.exe";
                if(longSet.Groups[1].Value.Equals("MAP",StringComparison.OrdinalIgnoreCase)&&Worlds.Find(val.Split('?')[0])!=null)
                    variables["MAP"]=Regex.Replace(val,@"(?i)(Password=)[^?]*","$1hidden");
                continue;
            }
            if(!line.Contains("ShooterGameServer",StringComparison.OrdinalIgnoreCase)&&!line.Contains("%EXE%",StringComparison.OrdinalIgnoreCase))continue;
            line=Regex.Replace(line,"%([a-z0-9_]{1,50})%",m=>variables.GetValueOrDefault(m.Groups[1].Value,m.Value),Opt);
            Match command=Run.Match(line);
            if(!command.Success||Worlds.Find(command.Groups["world"].Value) is not {} known)continue;
            if(target!=null)throw new InvalidDataException(L.S("В батнике несколько команд запуска. Выбери карту вручную."));
            map=known;target=line[command.Index..];
        }
        if(target==null||map==null)throw new InvalidDataException(L.S("В батнике не найдена однозначная команда запуска знакомой карты. Настрой сервер вручную."));
        var options=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(Match pair in Regex.Matches(target,@"(?:\?|\s-)([a-z0-9_]+)=([^?\s""]+)",Opt)){
            string key=pair.Groups[1].Value;
            if(key.Contains("password",StringComparison.OrdinalIgnoreCase)||key.Equals("SessionName",StringComparison.OrdinalIgnoreCase))continue;
            options[key]=pair.Groups[2].Value;
        }
        var p=basic.Info;
        int Num(string name,int def)=>options.TryGetValue(name,out var s)&&int.TryParse(s,out var number)?number:def;
        string[] values=basic.Rates.Values().Select(n=>n.ToString(CultureInfo.InvariantCulture)).ToArray();
        for(int i=0;i<values.Length;i++)if(options.TryGetValue(Rates.Keys[i],out string? val))values[i]=val;
        var mods=options.GetValueOrDefault("GameModIds")??options.GetValueOrDefault("ActiveMods");
        var invite=p with{Map=map.Code,Name=map.Label,GamePort=Num("Port",p.GamePort),QueryPort=Num("QueryPort",p.QueryPort),Mods=mods==null?p.Mods:mods=="0"?[]:Verified.Mods(mods)};
        string[] flags=ServerPlan.Kept.Where(k=>options.ContainsKey(k)&&Regex.IsMatch(options[k],@"^(?:true|false|[0-9]+(?:\.[0-9]+)?)$",Opt)).Select(k=>k+"="+options[k]).ToArray();
        var extra=new Dictionary<string,decimal>(basic.Tweaks??[]);
        foreach(var item in WorldRates.Optional.Values)
            if(options.TryGetValue(item.Key,out var raw)&&!ServerPlan.Kept.Contains(item.Key))
                extra[item.Key]=item.Read(raw);
        return (basic with{
            Tweaks=extra,Info=invite,Save=options.GetValueOrDefault("AltSaveDirectoryName","SavedArks"),
            NoBE=Regex.IsMatch(target,@"(?:\s|^)-NoBattlEye\b",Opt),Slots=Num("MaxPlayers",basic.Slots),
            ConsolePort=Num("RCONPort",basic.ConsolePort),Rates=Rates.From(values),Flags=flags,
            HasSensitive=target.Contains("ServerAdminPassword=",StringComparison.OrdinalIgnoreCase),Incomplete=true,
            RequiresJoinSecret=target.Contains("ServerPassword=",StringComparison.OrdinalIgnoreCase)
        }).Checked();
    }
}
