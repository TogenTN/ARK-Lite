using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace ArkLite;

// The adapter is a local hint only. It does not tell us who is in a Radmin network.
internal sealed record RadminStatus(bool Found,string[] Addresses)
{
    internal string? Unique=>Addresses.Length==1?Addresses[0]:null;
    internal const string Home="https://www.radmin-vpn.com/";
    internal static string Download(string code)=>code=="ru"?Home+"ru/":Home;
    internal static bool Usable(IPAddress ip)=>ip.AddressFamily==AddressFamily.InterNetwork&&!IPAddress.IsLoopback(ip)
        &&ip.GetAddressBytes() is [>0 and <224,_,_,_] and not [169,254,_,_];
    internal static RadminStatus Read()
    {
        var ips=new HashSet<string>(StringComparer.Ordinal);
        bool found=false;
        try{
            foreach(var adapter in NetworkInterface.GetAllNetworkInterfaces()){
                if(!adapter.Name.Contains("Radmin",StringComparison.OrdinalIgnoreCase)
                    &&!adapter.Description.Contains("Radmin",StringComparison.OrdinalIgnoreCase))continue;
                found=true;
                if(adapter.OperationalStatus!=OperationalStatus.Up)continue;
                try{
                    foreach(var item in adapter.GetIPProperties().UnicastAddresses)
                        if(Usable(item.Address)&&item.DuplicateAddressDetectionState is DuplicateAddressDetectionState.Preferred or DuplicateAddressDetectionState.Deprecated)
                            ips.Add(item.Address.ToString());
                }catch(NetworkInformationException){}
            }
        }catch(Exception e)when(e is NetworkInformationException or PlatformNotSupportedException or SocketException){}
        return new(found,ips.Order(StringComparer.Ordinal).ToArray());
    }
}

// Human-readable, offline invitation. No executable URI, filenames, password or RCON fields.
// A short address alone is accepted as well. The Steam query and game ports are distinct.
internal sealed record PlayAddress(string Host,int Game,int Query,Together? Full=null)
{
    internal string GameAddress=>Host+":"+Game;
    internal string Short=>GameAddress+":"+Query;
    internal static string Invite(Together input)
    {
        var p=input.Checked();
        return string.Join("/", "ARK1",p.Address+":"+p.GamePort+":"+p.QueryPort,p.Map,p.Branch,
            p.Version==""?"-":p.Version,p.Build.ToString(CultureInfo.InvariantCulture),
            Uri.EscapeDataString(p.Name),p.Mods.Length==0?"-":string.Join(',',p.Mods));
    }
    internal static PlayAddress Parse(string input,IEnumerable<Together>? favorites=null)
    {
        var value=input.Trim();
        if(value.Length==0||value.Length>6144||value.Any(char.IsControl))throw Format();
        if(favorites!=null){
            var matches=favorites.Where(x=>x.Name.Equals(value,StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            if(matches.Length>1)throw new InvalidDataException(L.S("Одинаковые названия. Выбери сервер в избранном."));
            if(matches.Length==1){
                var p=matches[0].Checked();return new(p.Address,p.GamePort,p.QueryPort,p);
            }
        }
        var fields=value.Split('/');
        bool full=fields.Length==8&&fields[0]=="ARK1";
        if(!full&&fields.Length!=1)throw Format();
        var parts=fields[full?1:0].Split(':');
        if(parts.Length>3||full&&parts.Length!=3)throw Format();
        string host=Verified.Host(parts[0]);
        int game=parts.Length>1?Verified.Port(parts[1],true):7777;
        int query=parts.Length>2?Verified.Port(parts[2]):game==7779?27016:27015;
        if(query==game||query==game+1)throw Format();
        if(!full){
            var known=favorites?.Where(p=>p.Address.Equals(host,StringComparison.OrdinalIgnoreCase)
                &&(parts.Length<2||p.GamePort==game)&&(parts.Length<3||p.QueryPort==query)).Take(2).ToArray();
            if(known is {Length:1})return new(host,known[0].GamePort,known[0].QueryPort,known[0].Checked());
            return new(host,game,query);
        }
        if(!uint.TryParse(fields[5],NumberStyles.None,CultureInfo.InvariantCulture,out uint build))throw Format();
        var profile=new Together(1,Catalog.App,Uri.UnescapeDataString(fields[6]),host,game,query,fields[2],fields[3],
            fields[4]=="-"?"":fields[4],build,fields[7]=="-"?[]:Verified.Mods(fields[7])).Checked();
        return new(host,game,query,profile);
    }
    static InvalidDataException Format()=>new(L.S("Вставь приглашение ARK1 или адрес вида 26.0.0.1:7779:27016."));
}
internal static class LocalProfile
{
    internal static string[] Scripts(string root)
    {
        var folder=Path.GetDirectoryName(GameSettings.Exe(root))!;
        if(!Directory.Exists(folder))return [];
        PathRules.CheckNoLinks(folder);
        return Directory.EnumerateFiles(folder,"*.bat")
            .Where(f=>Path.GetFileName(f).Contains("ark",StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(File.GetLastWriteTimeUtc).ThenBy(f=>f,StringComparer.OrdinalIgnoreCase).Take(500).ToArray();
    }
    internal static (ServerPlan Plan,string? Source) Suggest(string root,ServerPlan initial)
    {
        // Only suggest the latest ARK script. Never silently select an older save on parse failure.
        var first=Scripts(root).FirstOrDefault();
        if(first!=null){
            try{
                var plan=BatReader.Read(first,initial);
                if(File.Exists(Path.Combine(GameSettings.Saved(root),plan.Save,plan.Info.Map+".ark")))
                    return (plan,Path.GetFileName(first));
            }catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException
                or System.Text.RegularExpressions.RegexMatchTimeoutException){}
        }
        var saved=GameSettings.Saved(root);
        for(int i=1;i<=1000;i++){
            string name=initial.Info.Map+"_"+i.ToString("00",CultureInfo.InvariantCulture);
            if(!Directory.Exists(Path.Combine(saved,name))&&!File.Exists(Path.Combine(saved,name)))return(initial with{Save=name},null);
        }
        throw new IOException(L.S("Выбери папку мира вручную."));
    }
    internal static string Stamp(string root,ServerPlan plan)
    {
        string exe=GameSettings.Exe(root);
        PathRules.CheckNoLinks(exe);
        var file=new FileInfo(exe);
        if(!file.Exists)throw new IOException(L.S("Не найден ShooterGameServer.exe. Выбери папку сервера."));
        // A UI confirmation receipt, not an assertion of the origin of the game.
        var identity=new{file.FullName,file.Length,file.LastWriteTimeUtc,Plan=plan.Checked(),
            Rcon=GameSettings.RconOn(root),Protected=GameSettings.JoinConfigured(root)};
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(identity)));
    }
}
