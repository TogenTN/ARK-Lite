using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using SteamKit2;
using SteamKit2.Internal;

namespace ArkLite;

internal sealed record ServerView(string Name,string Map,int Online,int Slots,int? Ping,string Version,string[] People,bool Locked);
internal sealed record Listing(string Host,int Port,int Query,ServerView Details)
{
    internal string Key=>Host+":"+Query;
    internal static string Steam(string host,int query)
    {
        Verified.Port(query.ToString());
        return "steam://connect/"+Verified.Host(host)+":"+query;
    }
    internal static string ConsoleJoin(string host,int port)=>"open "+Verified.Host(host)+":"+Verified.Port(port.ToString(),true);
}
internal sealed partial class SteamSession
{
    // Request a single page from Steam's own directory. No automatic pings or IP enumeration.
    internal async Task<List<Listing>> BrowserAsync(CancellationToken token)
    {
        if(!authenticated)throw new IOException(L.S("Каталог Steam требует авторизации."));
        using var time=CancellationTokenSource.CreateLinkedTokenSource(token);time.CancelAfter(TimeSpan.FromSeconds(50));
        var api=client.GetHandler<SteamUnifiedMessages>()!.CreateService<GameServers>();
        var req=new CGameServers_MasterServerQuery_Request{appid=Catalog.App,
            query_data=new CMsgClientGMSServerQuery{app_id=Catalog.App,filter_text=@"\appid\346110",max_servers=80,region_code=255}};
        var message=await api.MasterServerQuery(req).ToTask().WaitAsync(TimeSpan.FromSeconds(25),time.Token);
        var result=message.Body.query_response;
        if(message.Result!=EResult.OK||result==null||!string.IsNullOrWhiteSpace(result.error))
            throw new IOException(L.S("Каталог Steam недоступен (")+message.Result+L.S("). Открой список в клиенте или добавь адрес вручную."));
        var servers=new List<Listing>();
        string Expand(string? value,uint i,string? fallback){
            if(!string.IsNullOrEmpty(value))return Verified.Visible(value);
            return i>0&&i<=result.server_strings.Count?Verified.Visible(result.server_strings[(int)i-1]):Verified.Visible(fallback);
        }
        var d=result.default_server_data;
        foreach(var s in result.servers.Take(80)){
            if(s.app_id!=0&&s.app_id!=Catalog.App)continue;
            uint ip=s.server_ip?.v4??0;
#pragma warning disable CS0612, CS0618
            if(ip==0)ip=s.deprecated_server_ip;
#pragma warning restore CS0612, CS0618
            if(ip==0)continue;
            var host=new IPAddress(BinaryPrimitives.ReverseEndianness(ip)).ToString();
            int port=(int)(s.game_port>0?s.game_port:d?.game_port??0),query=(int)(s.query_port>0?s.query_port:d?.query_port??0);
            if(query<=0||query>65535)continue;
            if(port<=0||port>=65535)port=7777;
            try{Verified.Host(host);}catch(InvalidDataException){continue;}
            string name=Expand(s.name_str,s.name_strindex,d?.name_str),map=Expand(s.map_str,s.map_strindex,d?.map_str);
            string ver=Expand(s.version_str,s.version_strindex,d?.version_str);
            int limit=(int)(s.max_players>0?s.max_players:d?.max_players??0);
            var item=new ServerView(string.IsNullOrWhiteSpace(name)?"ARK · "+host:name,map,(int)s.players,limit,null,ver,[],false);
            servers.Add(new(host,port,query,item));
        }
        return servers.DistinctBy(s=>s.Key).OrderByDescending(s=>s.Details.Online).ToList();
    }
}
// A2S_INFO / A2S_PLAYER, only for one explicitly selected ARK server.
internal static class ServerQuery
{
    static readonly byte[] AskInfo=[255,255,255,255,0x54,..Encoding.ASCII.GetBytes("Source Engine Query\0")];
    static readonly byte[] AskPlayers=[255,255,255,255,0x55,255,255,255,255];
    static async Task<byte[]> ReadAsync(UdpClient socket,CancellationToken ct)
    {
        var packet=(await socket.ReceiveAsync(ct)).Buffer;
        if(packet.Length<5)throw new InvalidDataException(L.S("Неполный ответ игрового сервера."));
        int prefix=BinaryPrimitives.ReadInt32LittleEndian(packet);
        if(prefix==-1)return packet;
        if(prefix!=-2||packet.Length<12)throw new InvalidDataException(L.S("Неизвестный ответ игрового сервера."));
        int id=BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(4));
        if(id<0)throw new InvalidDataException(L.S("Сервер сжимает ответ со списком игроков."));
        int count=packet[8];if(count is <1 or >24)throw new InvalidDataException();
        var parts=new byte[count][];
        for(int i=0;i<count;i++){
            if(i>0)packet=(await socket.ReceiveAsync(ct)).Buffer;
            if(packet.Length<12||BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(4))!=id||packet[8]!=count||packet[9]>=count||
                parts[packet[9]]!=null||packet.Length>8096)throw new InvalidDataException();
            parts[packet[9]]=packet[12..];
        }
        var all=parts.SelectMany(b=>b).ToArray();
        if(all.Length>=5&&BinaryPrimitives.ReadInt32LittleEndian(all)==-1)return all;
        return [255,255,255,255,..all];
    }
    static async Task<byte[]> Exchange(UdpClient socket,bool players,CancellationToken ct)
    {
        byte[] request=players?AskPlayers:AskInfo;
        await socket.SendAsync(request,ct);
        var reply=await ReadAsync(socket,ct);
        if(reply[4]==0x41&&reply.Length>=9){
            request=players?[..AskPlayers[..5],..reply[5..9]]:[..AskInfo,..reply[5..9]];
            await socket.SendAsync(request,ct);reply=await ReadAsync(socket,ct);
        }
        if(reply[4]!=(players?0x44:0x49))throw new InvalidDataException(L.S("Сервер не вернул данные ARK."));
        return reply;
    }
    static string Field(BinaryReader input){
        var b=new List<byte>();byte c;
        while((c=input.ReadByte())!=0){if(b.Count>=2048)throw new InvalidDataException();b.Add(c);}
        return Verified.Visible(Encoding.UTF8.GetString(b.ToArray()),100);
    }
    internal static ServerView Decode(byte[] reply,int elapsed)
    {
        if(reply.Length<12||reply[4]!=0x49)throw new InvalidDataException(L.S("Сервер не поддерживает этот формат."));
        using var r=new BinaryReader(new MemoryStream(reply));r.ReadBytes(6);
        string server=Field(r),map=Field(r),gameDir=Field(r),description=Field(r);
        var app=r.ReadUInt16();
        if(app!=unchecked((ushort)Catalog.App)&&!gameDir.Contains("ark",StringComparison.OrdinalIgnoreCase)&&
           !gameDir.Equals("ShooterGame",StringComparison.OrdinalIgnoreCase)&&!description.Contains("ARK:",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(L.S("Этот сервер не представился сервером ARK."));
        int people=r.ReadByte(),max=r.ReadByte();
        r.ReadByte();r.ReadByte();r.ReadByte();bool closed=r.ReadByte()!=0;r.ReadByte();
        string version=Field(r);
        return new(server,map,people,max,elapsed,version,[],closed);
    }
    internal static string[] Names(byte[] response)
    {
        if(response.Length<6||response[4]!=0x44)throw new InvalidDataException();
        using var r=new BinaryReader(new MemoryStream(response));r.ReadBytes(5);var total=r.ReadByte();
        var names=new List<string>();
        for(int i=0;i<total;i++){r.ReadByte();var name=Field(r);r.ReadInt32();r.ReadSingle();if(!string.IsNullOrWhiteSpace(name))names.Add(name);}
        return names.ToArray();
    }
    internal static async Task<ServerView> One(string host,int port,bool names,CancellationToken token)
    {
        Verified.Host(host);Verified.Port(port.ToString());
        using var time=CancellationTokenSource.CreateLinkedTokenSource(token);time.CancelAfter(5500);var ct=time.Token;
        try{
            var address=(await Dns.GetHostAddressesAsync(host,AddressFamily.InterNetwork,ct)).FirstOrDefault()??throw new IOException(L.S("Нет адреса IPv4."));
            Verified.Host(address.ToString());
            using var socket=new UdpClient(AddressFamily.InterNetwork);
            socket.Connect(address,port);
            var timer=Stopwatch.StartNew();var data=await Exchange(socket,false,ct);
            var view=Decode(data,(int)timer.ElapsedMilliseconds);
            if(names&&view.Online>0)try{
                var response=await Exchange(socket,true,ct);
                view=view with{People=Names(response)};
            }catch(Exception error)when(!token.IsCancellationRequested&&error is SocketException or InvalidDataException or IOException or OperationCanceledException){}
            return view;
        }catch(Exception ex)when(!token.IsCancellationRequested&&ex is SocketException or OperationCanceledException or EndOfStreamException){
            throw new IOException(L.S("Нет ответа ARK. Проверь адрес, порт запроса и доступность сервера. Некоторые серверы закрывают запросы."));
        }
    }
}
