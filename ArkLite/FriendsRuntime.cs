using System.Net;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed partial class Launcher
{
    readonly DispatcherTimer buddyTimer=new(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(950)};
    ContactService contacts=new(ContactBook.Empty,_=>{});
    FriendLink? boundFriendLink;
    Together? activeWorld;
    long nextLinkCheck,paintedRevision=-1;
    bool friendNetworkError,friendStorageError,contactSavedError;
    Action? paintFriends,paintFriendDialog,friendCountdown;
    Border? friendBeacon;
    ContactView[]? demoPeople;
    bool seeFavorites;
    static bool BadContacts(Exception e)=>e is InvalidDataException or IOException or UnauthorizedAccessException or CryptographicException or ArgumentException or JsonException or Win32Exception;
    void InitContacts()
    {
        if(preview)return;
        try{
            var vault=ContactVault.Default;
            contacts=new ContactService(vault.Load(),vault.Save);
        }catch(Exception e)when(BadContacts(e)){friendStorageError=true;}
        buddyTimer.Tick+=(_,_)=>PollFriends();
        if(contacts.Book.Enabled){PollFriends();buddyTimer.Start();}
        Closed+=(_,_)=>{
            buddyTimer.Stop();
            try{contacts.Dispose();}catch(Exception e)when(BadContacts(e)){}
        };
    }
    FriendStatus MyActivity()=>Presence() with{Lobby=LiveLobby()};
    FriendStatus Presence()
    {
        if(contacts.Book.ShareWorld&&mine!=null&&activeWorld is {} p){
            try{
                using var process=mine.Open();
                if(!process.HasExited)return new(Mood.Hosting,new(p.World.Code,p.GamePort,p.QueryPort));
            }catch(Exception e)when(BadContacts(e)||e is InvalidOperationException){}
        }
        return SteamFiles.Running("ShooterGame")||SteamFiles.Running("ShooterGame_BE")?
            new(Mood.Playing):FriendStatus.Default;
    }
    void PollFriends()
    {
        if(preview||!contacts.Book.Enabled)return;
        bool changed=false;
        try{
            if(Environment.TickCount64>=nextLinkCheck){
                nextLinkCheck=Environment.TickCount64+5000;
                var link=FriendLink.Current();
                if(link!=boundFriendLink||link!=null&&!contacts.Connected){
                    contacts.Disconnect();boundFriendLink=null;
                    if(link!=null){
                        contacts.Attach(new FriendSocket(link));boundFriendLink=link;
                    }
                    changed=true;
                }
                if(contacts.Connected&&contacts.Book.List.Length>0){
                    try{contacts.Activity=MyActivity();}
                    catch(Exception e)when(e is InvalidOperationException or Win32Exception or NotSupportedException){contacts.Activity=FriendStatus.Default;}
                }else contacts.Activity=FriendStatus.Default;
                if(friendNetworkError){friendNetworkError=false;changed=true;}
            }
            contacts.Tick();
            if(contactSavedError&&contacts.Connected){contacts.Flush();contactSavedError=false;changed=true;}
        }catch(Exception e)when(e is SocketException or InvalidOperationException or PlatformNotSupportedException){
            contacts.Disconnect();boundFriendLink=null;
            friendNetworkError=true;changed=true;
        }catch(Exception e)when(BadContacts(e)){
            contactSavedError=true;changed=true;
        }
        if(changed||paintedRevision!=contacts.Revision)RefreshContacts();
        else friendCountdown?.Invoke();
    }
    void RefreshContacts()
    {
        paintedRevision=contacts.Revision;
        WatchContacts();PaintBeacon();paintFriends?.Invoke();paintFriendDialog?.Invoke();
    }
    void PaintBeacon()
    {
        if(friendBeacon==null)return;
        bool notice=contacts.Incoming!=null;
        int online=People().Count(x=>x.Mood!=Mood.Away);
        friendBeacon.Visibility=notice||online>0?Visibility.Visible:Visibility.Collapsed;
        friendBeacon.Background=B(notice?Gold:Mint);
    }
    void SaveSocial(string name,bool enabled,bool share)
    {
        if(friendStorageError)return;
        if(!enabled){buddyTimer.Stop();boundFriendLink=null;lobbyShare=null;contacts.Activity=FriendStatus.Default;}
        try{contacts.Configure(name,enabled,share);}
        catch(Exception e)when(!enabled&&BadContacts(e)){
            RefreshContacts();
            throw new InvalidDataException(L.S("Видимость выключена на этот сеанс. Не удалось сохранить настройку. Проверь место на диске и права доступа."));
        }
        contactSavedError=false;nextLinkCheck=0;
        if(enabled&&preview){
            if(!contacts.Connected&&!demoNoVpn)contacts.Attach(new PreviewLine());
        }else if(enabled){
            PollFriends();buddyTimer.Start();
        }
        RefreshContacts();
    }
    void SocialAction(Action action)
    {
        try{action();}
        catch(InvalidDataException e){Info(L.S("Друзья"),e.Message,()=>OpenContacts());}
        catch(SocketException){contacts.Disconnect();boundFriendLink=null;friendNetworkError=true;OpenContacts();}
        catch(Exception e)when(BadContacts(e)){
            Info(L.S("Друзья"),L.S("Не удалось сохранить список друзей. Проверь свободное место и права доступа."));
        }
    }
    string MyStatus=>contactSavedError?L.S("Ошибка сохранения"):!contacts.Book.Enabled?L.S("Видимость выключена"):
        friendNetworkError?L.S("Порт друзей недоступен"):!contacts.Connected?L.S("Нет связи с Radmin VPN"):L.S("В сети");
    ContactView[] People()=>preview&&contacts.Book.Enabled&&demoPeople!=null?[..contacts.Views(),..demoPeople]:contacts.Views();
    static string ContactStatus(ContactView p)=>p.Mood switch{
        Mood.Playing=>L.S("Играет в ARK"),
        Mood.Hosting when p.World!=null=>L.S("Сервер")+"   ·   "+Worlds.Get(p.World.Map).Label,
        Mood.Here=>L.S("В лаунчере"),
        _=>p.SeenUtc<=0?L.S("Не в сети"):L.S("Был в сети")+"   "+DateTimeOffset.FromUnixTimeSeconds(p.SeenUtc).ToLocalTime().ToString("dd.MM  HH:mm",L.Culture)
    };
    static string ContactTint(ContactView p)=>p.Mood switch{Mood.Hosting=>Gold,Mood.Playing=>"#8BCCFF",Mood.Here=>Mint,_=>Muted};
    static void Avatar(Canvas c,ContactView p,double x,double y,double size)
    {
        string color=ContactTint(p);
        c.Dot(x,y,size,p.Mood==Mood.Away?Wash:p.Mood==Mood.Hosting?"#423324":p.Mood==Mood.Playing?"#18364B":Deep);
        c.T(StringInfo.GetNextTextElement(p.Nick).ToUpperInvariant(),x,y+size*.135,size,size*.45,color,700,TextAlignment.Center);
        c.Dot(x+size-13,y+size-13,15,Card);c.Dot(x+size-10,y+size-10,9,color);
    }
    string Notice()=>contacts.Note switch{
        SocialNote.Pending=>L.S("Жду ответа. Проверьте, что вы в одной сети Radmin VPN."),
        SocialNote.Delivered=>L.S("Заявка доставлена. Друг должен её принять."),
        SocialNote.Added=>L.S("Друг добавлен."),
        SocialNote.Declined=>L.S("Заявка отклонена."),
        SocialNote.Expired=>L.S("Время истекло. Обменяйтесь новым кодом."),
        SocialNote.Cancelled=>L.S("Заявка отменена."),
        SocialNote.Removed=>L.S("Контакт удалён."),
        _=>L.S("Статус виден, пока у обоих открыт ARK Lite.")
    };
    void ManageFriends()
    {
        if(friendStorageError){
            Info(L.S("Друзья"),L.S("Не удалось открыть friends-v1.dat. Проверь учётную запись Windows. Файл оставлен без изменений."));return;
        }
        if(!contacts.Book.Enabled&&contacts.Book.List.Length==0)SocialSettings();else OpenContacts();
    }
    // Preview pages use an in-memory wire with test addresses only. They never read a real contact book.
    sealed class PreviewLine:IFriendWire
    {
        public FriendLink Link{get;}=new(IPAddress.Parse("192.0.2.17"),24,0);
        internal byte[]? Offer;
        public void Send(IPAddress address,byte[] message){}
        public void Drain(Action<IPAddress,ReadOnlyMemory<byte>> receive){
            if(Offer!=null){receive(IPAddress.Parse("192.0.2.43"),Offer);Offer=null;}
        }
        public void Dispose(){}
    }
}
