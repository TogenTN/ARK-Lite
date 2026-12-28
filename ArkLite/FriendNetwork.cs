using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Buffers.Binary;
namespace ArkLite;

internal sealed record FriendLink(IPAddress Address,int Prefix,int Interface)
{
    internal static FriendLink? Current()
    {
        try{
            var routes=new List<FriendLink>();
            foreach(var n in NetworkInterface.GetAllNetworkInterfaces()){
                if(n.OperationalStatus!=OperationalStatus.Up||
                    !(n.Name.Contains("Radmin",StringComparison.OrdinalIgnoreCase)||n.Description.Contains("Radmin",StringComparison.OrdinalIgnoreCase)))continue;
                try{
                    var props=n.GetIPProperties();
                    var iface=props.GetIPv4Properties();
                    if(iface==null||iface.Index<1)continue;
                    foreach(var a in props.UnicastAddresses)
                        if(RadminStatus.Usable(a.Address)&&a.PrefixLength is >=8 and <=30&&
                            a.DuplicateAddressDetectionState==DuplicateAddressDetectionState.Preferred)
                            routes.Add(new(a.Address,a.PrefixLength,iface.Index));
                }catch(NetworkInformationException){}
            }
            return routes.Distinct().ToArray() is [var found]?found:null;
        }catch(Exception e)when(e is NetworkInformationException or SocketException or PlatformNotSupportedException){return null;}
    }
    internal bool Allows(IPAddress peer)
    {
        if(peer.AddressFamily!=AddressFamily.InterNetwork||Address.AddressFamily!=AddressFamily.InterNetwork||
            peer.Equals(Address)||Prefix is <8 or >30)return false;
        uint me=BinaryPrimitives.ReadUInt32BigEndian(Address.GetAddressBytes());
        uint them=BinaryPrimitives.ReadUInt32BigEndian(peer.GetAddressBytes());
        uint mask=uint.MaxValue<<(32-Prefix);
        return (me&mask)==(them&mask)&&(them&~mask)!=0&&(them&~mask)!=~mask;
    }
}
internal enum FriendAction:byte { Offer=1,Waiting=2,Declined=3,Cancelled=4,Question=5,Answer=6,Left=7 }
internal enum Mood:byte { Away, Here, Playing, Hosting }
internal sealed record SharedMap(string Map,int Game,int Query)
{
    internal bool Allowed=>Worlds.Find(Map)!=null&&Game is >0 and <=65534&&Query is >0 and <=65535&&Query!=Game&&Query!=Game+1;
}
internal sealed record FriendStatus(Mood Mode,SharedMap? World=null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] LobbyStatus? Lobby=null)
{
    internal static readonly FriendStatus Default=new(Mood.Here);
    internal bool Allowed=>(Lobby==null||Lobby.Allowed)&&
        (Mode==Mood.Hosting?World?.Allowed==true:World==null&&Mode is Mood.Here or Mood.Playing);
}
internal sealed record FriendFrame(Guid Id,string? Nick=null,byte[]? Secret=null,FriendStatus? Status=null)
{
    internal bool Valid(FriendAction action)
    {
        if(Id==Guid.Empty)return false;
        if(action==FriendAction.Offer)return Nick!=null&&ContactBook.Nickname(Nick)==Nick&&Secret?.Length==32&&Status==null;
        if(action is FriendAction.Question or FriendAction.Answer)
            return Nick!=null&&ContactBook.Nickname(Nick)==Nick&&Secret==null&&Status?.Allowed==true;
        return Nick==null&&Secret==null&&Status==null;
    }
}
internal static class FriendPackets
{
    // Header: magic, protocol version, packet type, source and destination.
    // All fields are authenticated. Contacts have independent keys.
    const int Header=12,Nonce=12,Tag=16;
    internal const int Max=1024;
    static readonly JsonSerializerOptions Json=new(LocalStore.Json){WriteIndented=false,MaxDepth=5};
    internal static byte[] Seal(IPAddress from,IPAddress to,FriendAction action,FriendFrame frame,byte[] key)
    {
        if(!frame.Valid(action))throw new InvalidDataException();
        var raw=JsonSerializer.SerializeToUtf8Bytes(frame,Json);
        try{
            if(raw.Length>Max-Header-Nonce-Tag)throw new InvalidDataException();
            var buffer=new byte[Header+Nonce+raw.Length+Tag];
            buffer[0]=0x41;buffer[1]=0x46;buffer[2]=2;buffer[3]=(byte)action;
            from.GetAddressBytes().CopyTo(buffer,4);to.GetAddressBytes().CopyTo(buffer,8);
            var nonce=buffer.AsSpan(Header,Nonce);RandomNumberGenerator.Fill(nonce);
            using var aes=new AesGcm(key,Tag);
            aes.Encrypt(nonce,raw,buffer.AsSpan(Header+Nonce,raw.Length),buffer.AsSpan(buffer.Length-Tag),buffer.AsSpan(0,Header));
            return buffer;
        }finally{CryptographicOperations.ZeroMemory(raw);}
    }
    internal static bool Inspect(ReadOnlySpan<byte> data,IPAddress from,IPAddress to,out FriendAction action)
    {
        action=default;
        if(data.Length is <=Header+Nonce+Tag or >Max||data[0]!=0x41||data[1]!=0x46||data[2]!=2||
            !data.Slice(4,4).SequenceEqual(from.GetAddressBytes())||!data.Slice(8,4).SequenceEqual(to.GetAddressBytes()))return false;
        action=(FriendAction)data[3];return Enum.IsDefined(action);
    }
    internal static FriendFrame? Read(ReadOnlySpan<byte> data,FriendAction action,byte[] key)
    {
        if(data.Length is <=Header+Nonce+Tag or >Max)return null;
        Span<byte> raw=stackalloc byte[data.Length-Header-Nonce-Tag];
        try{
            using var aes=new AesGcm(key,Tag);
            aes.Decrypt(data.Slice(Header,Nonce),data.Slice(Header+Nonce,raw.Length),data[^Tag..],raw,data[..Header]);
            var message=JsonSerializer.Deserialize<FriendFrame>(raw,Json);
            return message!=null&&message.Valid(action)?message:null;
        }catch(Exception e)when(e is CryptographicException or JsonException or ArgumentException or InvalidDataException){return null;}
        finally{CryptographicOperations.ZeroMemory(raw);}
    }
}
internal interface IFriendWire:IDisposable
{
    FriendLink Link{get;}
    void Send(IPAddress address,byte[] message);
    void Drain(Action<IPAddress,ReadOnlyMemory<byte>> receive);
}
internal sealed class FriendSocket:IFriendWire
{
    internal const int Port=34862;
    const int UnicastInterface=31; // Windows SDK ws2ipdef.h IP_UNICAST_IF
    readonly Socket socket;
    readonly byte[] buffer=new byte[FriendPackets.Max+1];
    public FriendLink Link{get;}
    readonly int port;
    internal int LocalPort=>port;
    internal FriendSocket(FriendLink link,int targetPort=Port)
    {
        Link=link;
        if(!IPAddress.IsLoopback(link.Address)&&(targetPort!=Port||link.Interface<=0||FriendLink.Current()!=link))
            throw new IOException(L.S("Для друзей включи Radmin VPN."));
        socket=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp);
        try{
            socket.ExclusiveAddressUse=true;
            socket.EnableBroadcast=false;
            if(link.Interface>0)
                socket.SetSocketOption(SocketOptionLevel.IP,(SocketOptionName)UnicastInterface,IPAddress.HostToNetworkOrder(link.Interface));
            socket.Bind(new IPEndPoint(link.Address,targetPort));
            port=((IPEndPoint)socket.LocalEndPoint!).Port;
            socket.Blocking=false;
        }catch{socket.Dispose();throw;}
    }
    public void Send(IPAddress address,byte[] message)
    {
        if(!Link.Allows(address)||message.Length>FriendPackets.Max)return;
        try{socket.SendTo(message,new IPEndPoint(address,port));}
        catch(SocketException e)when(e.SocketErrorCode is SocketError.WouldBlock or SocketError.NoBufferSpaceAvailable or
            SocketError.HostUnreachable or SocketError.NetworkUnreachable or SocketError.ConnectionReset){}
    }
    public void Drain(Action<IPAddress,ReadOnlyMemory<byte>> receive)
    {
        // A short, bounded non-blocking pass. No discovery probe, multicast, or DNS lookup.
        for(int i=0;i<32&&socket.Poll(0,SelectMode.SelectRead);i++){
            EndPoint from=new IPEndPoint(IPAddress.Any,0);
            int n;
            try{n=socket.ReceiveFrom(buffer,ref from);}
            catch(SocketException e)when(e.SocketErrorCode is SocketError.WouldBlock or SocketError.ConnectionReset
                or SocketError.MessageSize or SocketError.HostUnreachable){continue;}
            if(n is >0 and <=FriendPackets.Max&&from is IPEndPoint peer&&peer.Port==port&&Link.Allows(peer.Address))
                receive(peer.Address,buffer.AsMemory(0,n));
        }
    }
    public void Dispose()=>socket.Dispose();
}
