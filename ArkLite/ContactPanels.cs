using System.Windows;
using System.Windows.Controls;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed partial class Launcher
{
    void PaintContacts(Canvas b,Action<Together> choose)
    {
        b.Children.Clear();
        Switch(b,19,16,391,L.S("Друзья"),L.S("Избранное"),seeFavorites,x=>{seeFavorites=x;paintFriends?.Invoke();});
        if(seeFavorites){
            if(friends.Count==0){
                b.Icon("online",186,107,54,Mint);
                b.Para(L.S("Здесь появятся серверы, к которым ты подключался по приглашению."),35,188,359,94,16,Sub);
            }else{
                int i=0;foreach(var p in friends.Take(3)){
                    var f=b.Hit(p.Name,16,75+(i++*81),397,74,()=>choose(p)).Face();
                    f.Scene(Worlds.Index(p.World.Depot),8,6,71,58);
                    f.T(p.Name,95,6,245,17,Text,650);f.T(p.World.Label,96,35,241,14,Sub);
                    f.Icon("next",357,24,21,Muted);
                }
            }
            b.Rule(25,319,379);
            b.Action(L.S("Браузер серверов"),24,328,381,48,()=>Browse(0,false),"online",false,true,Mint);
            return;
        }
        var list=People();
        if(contacts.Incoming is {} request){
            b.Icon("people",190,98,49,Gold);
            b.T(L.S("Новая заявка"),23,167,382,20,Text,650,TextAlignment.Center);
            b.T(request.Nick,26,208,375,17,Mint,600,TextAlignment.Center);
            b.Action(L.S("Посмотреть заявку"),37,303,355,57,ManageFriends,"people",true);
            return;
        }
        if(list.Length==0){
            b.Dot(175,89,79,Deep);
            b.Icon("people",194,107,41,Mint);
            b.T(L.S("Друзья в ARK Lite"),19,180,391,20,Text,650,TextAlignment.Center);
            b.T(contacts.Outgoing!=null?Notice():L.S("Обменяйтесь кодом в одной сети Radmin VPN."),27,220,375,14,Sub,400,TextAlignment.Center,58,true);
            b.Action(contacts.Outgoing!=null?L.S("Мои заявки"):L.S("Мой код и друзья"),34,302,361,57,ManageFriends,"people",false,false,Mint,16);
            return;
        }
        int row=0;
        foreach(var item in list.Take(3)){
            var c=b.Hit(item.Nick,16,76+(row++*80),397,73,()=>ContactDetails(item.Host)).Face();
            Avatar(c,item,10,11,49);
            c.T(item.Nick,77,8,248,17,Text,650);c.T(ContactStatus(item),77,36,277,14,ContactTint(item));
            c.Icon(item.World!=null?"play":"next",355,25,20,item.World!=null?Mint:Sub);
        }
        b.Rule(25,319,379);
        b.Action(L.S("Все друзья"),21,331,196,45,ManageFriends,"people",false,true,Mint);
        b.T(contacts.Connected?L.F($"В сети {list.Count(x=>x.Mood!=Mood.Away)} из {list.Length}"):MyStatus,224,344,175,14,Sub,500,TextAlignment.Right);
    }
    void SocialSettings(string? code=null,Action? consumed=null)
    {
        if(friendStorageError){ManageFriends();return;}
        bool on=contacts.Book.Enabled;
        bool share=contacts.Book.ShareWorld;
        var c=Dialog(on?L.S("Настройки друзей"):L.S("Друзья в ARK Lite"),720,557);
        var name=c.Field(L.S("Твоё имя для друзей"),contacts.Book.Nick,30,82,659,24);
        name.Loaded+=(_,_)=>{if(!on)name.Focus();};
        c.Para(L.S("Статус видят только добавленные друзья в одной сети Radmin VPN. Оба лаунчера должны быть открыты. При следующем запуске связь восстановится автоматически."),31,169,651,100,15,Sub);
        var option=c.Panel(30,274,660,86);
        void Paint(){
            option.Children.Clear();
            var f=option.Hit(L.S("Показывать мой сервер"),0,0,660,86,()=>{share=!share;Paint();},Card,Line).Face();
            f.Icon("rack",16,29,26,share?Mint:Sub);
            f.T(L.S("Показывать мой сервер"),57,11,498,17,Text,650);
            f.T(L.S("Друзья увидят карту и порты сервера, запущенного здесь."),57,42,516,14,Sub);
            f.Toggle(595,31,share);
        }
        Paint();
        c.Para(L.S("Выключи видимость, чтобы прекратить обмен статусами. Список друзей сохранится на этом ПК."),31,381,650,65,14,Sub);
        var save=c.Validate(378,68,()=>{
            var nick=ContactBook.Nickname(name.Text);
            SocialAction(()=>{
                SaveSocial(nick,true,share);seeFavorites=false;
                if(code!=null)AddContact(code,consumed);else OpenContacts();
            });
        });
        c.Action(L.S("Отмена"),30,472,145,53,()=>{if(on)OpenContacts();else Dismiss();});
        if(on)c.Action(L.S("Выключить видимость"),183,472,250,53,()=>SocialAction(()=>{
            SaveSocial(contacts.Book.Nick,false,share);Dismiss();Draw();
        }),"minus",false,true,Danger);
        c.Action(on?L.S("Сохранить"):L.S("Включить друзей"),443,472,246,53,save,"check",true);
        name.KeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Enter){e.Handled=true;save();}};
    }
    void OpenContacts(int pageNumber=0)
    {
        if(!contacts.Book.Enabled&&contacts.Book.List.Length==0){ManageFriends();return;}
        var c=Dialog(L.S("Друзья"),787,678);
        c.Action(L.S("Лобби"),437,19,222,42,()=>Lobby(),"people",false,true,Mint);
        c.Tool(L.S("Настройки друзей"),"settings",671,19,46,42,()=>SocialSettings());
        var panel=c.Panel(26,78,735,571);
        void Paint(){
            panel.Children.Clear();
            var p=panel;
            var list=People();
            p.Dot(6,12,10,contacts.Connected?Mint:Gold);
            p.T(contacts.Book.Nick,28,1,315,21,Text,650);
            p.T(MyStatus,29,36,271,14,contacts.Connected?Mint:Gold,600);
            var issue=p.Action(L.S("Мой код"),329,1,168,50,MyFriendCode,"share");
            var add=p.Action(L.S("Добавить друга"),509,1,222,50,()=>AddContact(),"add",true);
            if(!contacts.Connected||contacts.Incoming!=null||contacts.Outgoing!=null){
                issue.IsEnabled=add.IsEnabled=false;
                issue.Opacity=add.Opacity=.42;
            }
            if(contacts.Incoming is {} incoming){
                p.Box(2,81,728,82,"#2C2721",11,"#665138");
                p.T(contacts.Book.List.Any(x=>x.Host==incoming.Address.ToString())?L.S("Заменить контакт с этим адресом?"):L.S("Новая заявка"),18,92,364,14,Gold,600);
                p.T(incoming.Nick+"   ·   "+incoming.Address,18,119,364,16,Text,600);
                p.Action(L.S("Отклонить"),386,98,151,47,()=>SocialAction(()=>{contacts.Respond(false);RefreshContacts();}),"close");
                p.Action(L.S("Принять"),553,98,158,47,()=>SocialAction(()=>{contacts.Respond(true);RefreshContacts();}),"check",true);
            }else if(!contacts.Book.Enabled){
                p.Box(2,81,728,82,Wash,11);
                p.Para(L.S("Обмен статусами выключен. Можно просмотреть список или удалить друга."),18,94,472,65,14,Sub);
                p.Action(L.S("Включить друзей"),510,99,202,46,()=>SocialSettings(),"people",true);
            }else if(!contacts.Connected){
                p.Box(2,81,728,82,Wash,11);
                p.Para(friendNetworkError?L.S("Проверь порт UDP 34862 и доступ ARK Lite к сети Radmin."):L.S("Включи Radmin VPN и войди в одну сеть с другом. Лаунчер проверит связь автоматически."),18,94,506,65,14,Sub);
                p.Action(L.S("Как настроить"),536,99,179,46,VpnHelp,"help");
            }else if(contacts.Outgoing!=null){
                p.Box(2,81,728,82,Deep,11);
                p.Para(Notice(),18,95,512,65,15,Text);
                p.Action(L.S("Отменить заявку"),535,99,181,45,()=>SocialAction(()=>{contacts.Cancel();RefreshContacts();}),"close");
            }else{
                p.Icon("shield",8,95,22,Mint);p.Para(Notice(),44,92,666,64,15,Sub);
            }
            p.T(L.F($"В сети {list.Count(x=>x.Mood!=Mood.Away)} из {list.Length}"),5,183,448,17,Text,600);
            int step=Math.Min(Math.Max(0,pageNumber),Math.Max(0,(list.Length-1)/4));
            p.Pager(step,list.Length,4,560,175,n=>OpenContacts(n));
            p.Rule(4,222,725);
            if(list.Length==0){
                p.Dot(328,275,78,Deep);p.Icon("people",349,294,37,Mint);
                p.T(L.S("Добавь первого друга"),42,375,650,23,Text,650,TextAlignment.Center);
                p.T(L.S("Отправь свой код другу или введи его код."),44,418,646,16,Sub,400,TextAlignment.Center,74,true);
            }
            int i=0;
            foreach(var item in list.Skip(step*4).Take(4)){
                int y=232+i++*84;
                var f=p.Hit(item.Nick,1,y,729,76,()=>ContactDetails(item.Host),Card,Line).Face();
                Avatar(f,item,18,13,48);
                f.T(item.Nick,84,10,418,17,Text,650);f.T(ContactStatus(item),85,38,451,14,ContactTint(item));
                if(item.World!=null)f.T(L.S("Войти в мир"),512,25,163,15,Mint,600,TextAlignment.Right);
                f.Icon("next",687,28,20,Sub);
            }
        }
        paintFriendDialog=Paint;Paint();
    }
    void AddContact(string? initial=null,Action? consumed=null)
    {
        if(!contacts.Book.Enabled){SocialSettings(initial,consumed);return;}
        if(!contacts.Connected){OpenContacts();return;}
        if(contacts.Outgoing!=null||contacts.Incoming!=null){OpenContacts();return;}
        var c=Dialog(L.S("Добавить друга"),719,422,()=>OpenContacts());
        var field=c.Field(L.S("Код друга"),initial??"",31,94,655,64);
        field.Loaded+=(_,_)=>field.Focus();
        c.T("AF2-…",33,173,632,14,Muted);
        c.Para(L.S("После подтверждения вы будете видеть статусы друг друга. Отправляй заявки только знакомым людям."),31,222,650,81,16,Sub);
        var submit=c.Validate(210,94,()=>{
            contacts.Request(field.Text);
            field.Clear();consumed?.Invoke();seeFavorites=false;RefreshContacts();OpenContacts();
        });
        void Submit()=>SocialAction(submit);
        field.KeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Enter){e.Handled=true;Submit();}};
        c.Action(L.S("Назад"),31,334,166,53,()=>OpenContacts(),"back");
        c.Action(L.S("Отправить заявку"),376,334,310,53,Submit,"people",true);
    }
    void MyFriendCode()
    {
        if(!contacts.Book.Enabled||!contacts.Connected||contacts.Incoming!=null||contacts.Outgoing!=null){ManageFriends();return;}
        SocialAction(()=>{
            if(contacts.Code==null)contacts.Issue();
            var c=Dialog(L.S("Мой код"),744,453,()=>OpenContacts());
            c.T(contacts.Book.Nick,31,75,465,19,Text,650);
            var time=c.T("",495,79,217,16,Mint,600,TextAlignment.Right);
            c.Box(31,128,681,70,"#0A151F",10,Line);
            c.T(contacts.Code!,45,148,654,20,Mint,650,TextAlignment.Center,38,false,new("Consolas"));
            c.Para(L.S("Отправь этот код лично одному другу. Он содержит твой адрес Radmin и действует 10 минут. Когда придёт заявка, проверь имя и нажми «Принять»."),32,231,674,110,16,Sub);
            c.Action(L.S("Отозвать код"),31,367,218,52,()=>{contacts.Revoke();OpenContacts();},"close");
            Button? copy=null;
            copy=c.Action(L.S("Копировать код"),388,367,325,52,()=>{
                if(contacts.Code is not {} currentCode){OpenContacts();return;}
                if(!preview){
                    try{Clipboard.SetText(currentCode);}
                    catch(ExternalException){
                        Info(L.S("Мой код"),L.S("Буфер обмена занят. Попробуй скопировать код ещё раз."),MyFriendCode);
                        return;
                    }
                }
                var f=copy!.Face();f.Children.Clear();f.T(L.S("Скопировано"),0,14,325,16,Ink,650,TextAlignment.Center);
            },"copy",true);
            paintFriendDialog=friendCountdown=()=>{
                if(contacts.Code==null||!contacts.Connected){OpenContacts();return;}
                time.Text=TimeSpan.FromSeconds(contacts.SecondsLeft).ToString(@"mm\:ss");
            };
            paintFriendDialog();
        });
    }
    void ContactDetails(string host)
    {
        var c=Dialog(L.S("Друг"),634,424,()=>OpenContacts());
        var panel=c.Panel(30,85,575,305);
        void Paint(){
            var p=People().SingleOrDefault(i=>i.Host==host);
            if(p==null){OpenContacts();return;}
            panel.Children.Clear();
            Avatar(panel,p,4,6,72);panel.T(p.Nick,98,7,471,24,Text,650);
            panel.T(ContactStatus(p),99,46,463,16,ContactTint(p),600);
            panel.Rule(2,110,570);
            panel.T("Radmin VPN    ·    "+p.Host,3,137,565,16,Sub);
            if(p.World!=null)panel.Action(L.S("Войти в мир"),253,245,318,53,()=>{
                if(People().SingleOrDefault(i=>i.Host==host)?.World is {} current)
                    AskJoin(host,current.Game,current.Query,p.Nick);
                else OpenContacts();
            },"play",true);
            else panel.Action(L.S("К списку друзей"),310,245,261,53,()=>OpenContacts(),"back");
            panel.Action(L.S("Удалить друга"),1,245,211,53,()=>{
                Question(L.S("Удалить друга?"),p.Nick+"\n"+L.S("Обмен статусами прекратится. Чтобы снова добавить друга, понадобится новый код."),L.S("Удалить друга"),()=>SocialAction(()=>{
                    contacts.Remove(host);
                    if(preview&&demoPeople!=null)demoPeople=demoPeople.Where(b=>b.Host!=host).ToArray();
                    if(!contacts.Book.Enabled&&contacts.Book.List.Length==0)Dismiss();else OpenContacts();
                    RefreshContacts();
                }),()=>ContactDetails(host));
            },"close",false,true,Danger);
        }
        paintFriendDialog=Paint;Paint();
    }
}
