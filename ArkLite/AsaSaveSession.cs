using System.Net.NetworkInformation;
namespace ArkLite;

// A host-side receipt stores no password and never supplies a hostname or path.
// A restarted launcher must match the live local EXE, PID and creation time
// before it can use the server's own INI for a save-and-stop request.
internal sealed record AsaSaveSession(int Version,int Pid,long Started,uint Map,int GamePort,
    bool AutoSave,bool Managed,int ConsolePort)
{
    internal static string PathFor(AsaServer host)
        =>Path.Combine(host.Lib.Apps,"ArkLite-2430930","save-session-v1.json");
    internal static AsaSaveSession? Load(AsaServer host)
    {
        var path=PathFor(host);PathRules.CheckNoLinks(path);
        if(!File.Exists(path))return null;
        try{
            var saved=LocalStore.Read<AsaSaveSession>(path,4096);
            if(saved.Version!=1||saved.Pid<=0||saved.Started<=0||
               !AsaMap.All.Any(m=>m.Depot==saved.Map)||saved.GamePort is <1 or >65534||
               saved.AutoSave&&(saved.ConsolePort is <1 or >65535)||saved.Managed&&!saved.AutoSave)return null;
            return saved;
        }catch(Exception e)when(e is IOException or InvalidDataException or JsonException or UnauthorizedAccessException){return null;}
    }
    internal bool Matches(AsaServer host,LocalServer server)=>Pid==server.Pid&&Started==server.StartUtc
        &&string.Equals(host.Executable,server.Exe,StringComparison.OrdinalIgnoreCase);
    internal static int Port(IniDoc doc)
    {
        var raw=doc.Get(GameSettings.ServerSection,"RCONPort");
        return string.IsNullOrWhiteSpace(raw)?27020:Verified.Port(raw);
    }
    internal static bool Enabled(IniDoc doc)=>string.Equals(doc.Get(GameSettings.ServerSection,"RCONEnabled"),
        "True",StringComparison.OrdinalIgnoreCase);
    internal static bool NeedsNewPassword(IniDoc doc)
    {
        string key=doc.Get(GameSettings.ServerSection,"ServerAdminPassword")??"";
        return key.Length>0&&(key.Length<12||key.Length>256||key.Any(char.IsControl)||
            key.Equals(doc.Get(GameSettings.ServerSection,"ServerPassword"),StringComparison.Ordinal));
    }
    internal static void SetUp(IniDoc doc,bool enable,bool reset,int gamePort,AsaSaveSession? previous)
    {
        const string section=GameSettings.ServerSection;
        if(!enable){
            if(previous is {Managed:true}&&Enabled(doc)&&Port(doc)==previous.ConsolePort)
                doc.Change(new(section,"RCONEnabled","False"));
            return;
        }
        int port=Port(doc);
        if(port==gamePort||port==gamePort+1||
           IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(x=>x.Port==port))
            throw new IOException(L.S("Порт RCON занят. Проверь настройки сервера или отключи сохранение при остановке."));
        string? admin=doc.Get(section,"ServerAdminPassword");
        if(string.IsNullOrWhiteSpace(admin)||reset&&NeedsNewPassword(doc)){
            admin=Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
            doc.Change(new(section,"ServerAdminPassword",admin));
        }
        if(NeedsNewPassword(doc))throw new InvalidDataException(L.S("Нужен отдельный пароль администратора от 12 символов. Пароль игроков должен отличаться."));
        doc.Change(new(section,"RCONPort",port.ToString(CultureInfo.InvariantCulture)));
        doc.Change(new(section,"RCONEnabled","True"));
    }
    internal static AsaSaveSession Prepare(AsaServer host,AsaProfile p,bool enabled,bool reset,IniDoc user)
    {
        var old=Load(host);
        bool managed=enabled&&(!Enabled(user)||old is {Managed:true}&&old.ConsolePort==Port(user));
        SetUp(user,enabled,reset,p.Port,old);
        return new(1,0,0,p.Map,p.Port,enabled,managed,enabled?Port(user):0);
    }
    internal AsaSaveSession StartedOn(AsaServer host,LocalServer process)
    {
        var live=this with{Pid=process.Pid,Started=process.StartUtc};
        if(!live.Matches(host,process))throw new IOException(L.S("Локальный сервер уже остановлен."));
        return live;
    }
    internal void Remember(AsaServer host)=>LocalStore.Save(PathFor(host),this);
    internal string Credential(AsaServer host,LocalServer running)
    {
        if(!AutoSave||!Matches(host,running)||host.Running()!=running)
            throw new IOException(L.S("Сервер уже сменился. Обнови статус."));
        using var process=running.Open();
        var ini=new IniDoc(GameSettings.UserFile(host.Root,true));
        if(!Enabled(ini)||Port(ini)!=ConsolePort||NeedsNewPassword(ini)||process.HasExited)
            throw new IOException(L.S("Настройки RCON изменились. Сервер оставлен включённым. Проверь настройки и сохрани мир в игре."));
        var key=ini.Get(GameSettings.ServerSection,"ServerAdminPassword");
        if(string.IsNullOrWhiteSpace(key))throw new IOException(L.S("Нужен пароль RCON этого локального сервера."));
        return key;
    }
}
