using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed partial class Launcher
{
    string? scriptHint;
    string addressDraft="";
    bool demoNoVpn;
    RadminStatus Adapter()=>preview?demoNoVpn?new(false,[]):new(true,["192.0.2.17"]):RadminStatus.Read();
    void SimplePage()
    {
        switch(page){
            case Deck.Host:SimpleHost();break;
            case Deck.Friends:SimpleJoin();break;
            default:
                if(!style.Ascended&&!SmallHome&&(!home||installed==null||!(preview?installed.Flags==4:installed.Complete))){
                    Hero();
                    if(home)MyGame();else SimpleInstall();
                    break;
                }
                StudioBanner();
                if(SmallHome)break;
                if(AsaLanding)DrawAscended();else DrawEvolved(installed!);
                break;
        }
    }
    void SimpleInstall()
    {
        var cfg=Choice;
        view.T(L.S("Установка"),36,326,402,26,Text,700);
        view.Action(L.S("Все параметры"),867,321,217,45,Details,"settings",false,true,Mint);
        var a=view.Sheet(36,388,510,365);
        a.Scene(0,13,13,484,205,11);
        a.Box(13,13,484,205,"Transparent",11).Background=new LinearGradientBrush(B("#13071318").Color,B("#F509141C").Color,90);
        a.T(selection.Count==1?"The Island":L.S("The Island  +  ещё ")+(selection.Count-1),29,126,431,26,Text,700);
        a.T(branch==Branch.PreAquatica?L.S("Версия")+" 358.25":L.S("Основная версия игры"),31,171,435,15,Mint,600).ToolTip=branch.Id();
        a.Action(L.S("Выбрать карты"),22,234,224,53,Maps,"maps");
        a.Action(L.S("Версия игры"),260,234,228,53,Details,"balance");
        var room=InstallRoom.For(cfg,staged,FreeSelected,staged&&ResumeAvailable);
        var disk=a.Hit(L.S("Выбрать библиотеку"),22,299,466,49,()=>Drives(),Bg,Line);
        disk.ToolTip=library?.Root??L.S("Выбрать библиотеку Steam");
        var row=disk.Face();
        row.Icon("disk",15,14,21,Sub);
        row.T(library==null?L.S("Добавить диск"):L.F($"{library.Short}    ·    {Catalog.SimpleSize(room.Free)} свободно"),
            48,13,374,15,room.Gap>0?Gold:Text,550);
        row.Icon("expand",425,13,22,Sub);
        var b=view.Sheet(566,388,518,365);
        Switch(b,24,20,470,L.S("Через Steam"),L.S("Сразу сжимать"),staged,x=>{staged=x;Draw();});
        b.T(room.Resume?L.S("Свободно на диске"):L.S("Для установки с запасом"),27,87,222,15,Sub,550);
        b.T(room.Resume?Catalog.SimpleSize(room.Free):"≈ "+Catalog.SimpleSize(room.Recommended),24,112,222,28,room.Gap>0?Gold:Text,700);
        b.Box(254,90,1,56,Line,0);
        b.T(L.S("Прогноз после сжатия"),276,87,218,15,Sub,550);
        b.T("≈ "+Catalog.SimpleSize(room.After),274,112,220,28,Mint,700);
        b.Rule(25,164,468);
        string note=room.Resume?L.S("Готовые файлы проверим и пропустим."):
            room.Gap>0&&library!=null?L.F($"До ориентира не хватает {DiskRoom.Missing(room.Gap)}.")+" "+
                (!staged&&InstallRoom.For(cfg,true,room.Free).Gap==0?L.S("Попробуй «Сразу сжимать»."):L.S("Выбери меньше карт или другой диск.")):
            staged?L.S("Каждый готовый файл проверяется и по возможности сжимается. Вход по QR-коду Steam Guard."):
            L.S("Steam установит игру целиком. Затем ARK Lite сожмёт её файлы.");
        b.Para(note,27,177,465,66,15,room.Gap>0?Gold:Sub);
        b.Action(client==null?L.S("Установить Steam"):staged?room.Resume?L.S("Продолжить загрузку"):L.S("Скачивать и сразу сжимать"):L.S("Установить через Steam"),24,244,470,56,StartChoice,staged?"qr":"download",true,fs:17);
        b.T(room.Resume?L.S("Экспериментальный режим  ·  QR"):L.S("Скачать из Steam")+"  ≈ "+Catalog.SimpleSize(cfg.Download),28,320,275,14,Sub,500);
        b.Action(mode.Label(),309,308,187,44,Details,"max",false,true,Mint,15);
        SteamNotice();
    }
    void SimpleHost()
    {
        LoadHost();
        if(ServerRoot is not {} root||hostPlan is not {} plan||!preview&&!File.Exists(GameSettings.Exe(root))){
            HostView();return;
        }
        var p=plan.Info;
        bool running=preview?previewServer:LocalServer.Find(root)!=null;
        WorkspaceHero(L.S("ЛОКАЛЬНЫЙ ХОСТ"),L.S("Мой сервер"),p.Branch+"   ·   "+p.Version+"   ·   "+(plan.NoBE?L.S("Без BattlEye"):L.S("Штатный запуск")));
        var a=view.Sheet(36,224,542,395);
        a.Scene(Worlds.Index(p.World.Depot),12,12,518,240,12);
        a.Box(12,12,518,240,"Transparent",12).Background=new LinearGradientBrush(B("#1209131C").Color,B("#F309141F").Color,90);
        a.Box(26,25,177,34,"#D0101C25",9);
        a.Dot(39,38,8,running?Mint:Gold);a.T(running?L.S("Процесс запущен"):L.S("Остановлен"),56,29,141,16,Text,600);
        a.T(p.World.Label,27,148,478,31,Text,700);
        a.T(plan.Save,29,198,477,17,"#D6E7EE",500).Hint(scriptHint??plan.Save);
        a.Action(running?L.S("Войти в мир"):L.S("Запустить и играть"),24,278,494,55,()=>{if(running)EnterLocal(plan);else QuickStart();},"play",true,fs:18);
        if(running){
            a.Action(L.S("Управление миром"),24,341,244,41,()=>AdminPanel(),"settings",false,true,Mint);
            a.Action(L.S("Остановить сервер"),274,341,244,41,()=>ConfirmStart(false,true),"stop",false,true,Danger);
        }
        else a.Action(L.S("Сменить мир"),132,341,280,41,()=>ServerProfiles(),"maps",false,true,Sub);
        var b=view.Sheet(598,224,486,395);
        b.T(p.Name,26,22,432,23,Text,700).ToolTip=p.Name;
        b.T(L.F($"Мест — {plan.Slots}    ·    Модов — {p.Mods.Length}"),27,64,428,17,Sub);
        b.Rule(24,110,434);
        void Option(int y,string title,string icon,string note,Action action){
            var f=b.Hit(title,13,y,460,78,action).Hint(HelpHints.Find(title)??note).Face();
            f.Icon(icon,12,24,25,Mint);
            if(title==L.S("Рейты")){
                f.T(title,53,8,356,19,Text,650);f.T(note,53,39,356,16,Sub);
            }else f.T(title,53,23,356,19,Text,650);
            f.Icon("next",414,27,20,Sub);
        }
        Option(122,L.S("Рейты"),"fast",L.F($"Опыт ×{plan.Rates.Xp:0.##}   ·   Сбор ×{plan.Rates.Harvest:0.##}"),()=>RateEditor(plan));
        Option(204,L.S("Все параметры"),"settings",L.S("Моды, защита и консоль"),Details);
        b.Action(L.S("Пригласить друга"),25,304,436,57,()=>QuickInvite(plan),"share",false,false,Mint,17);
        VpnStrip();
        SteamNotice(true);
    }
    void SimpleJoin()
    {
        WorkspaceHero("ARK LITE   /   TOGETHER",L.S("Вместе"),L.S("Добавляй друзей по коду или заходи на сервер по приглашению."));
        var a=view.Sheet(36,224,598,395);
        a.Icon("people",27,26,26,Mint);
        a.T(L.S("Подключиться"),69,20,488,23,Text,650);
        var code=a.Field(L.S("Код друга, приглашение или адрес"),addressDraft,27,95,544,6144);

        a.T("AF2-…      /      ARK1/…      /      192.0.2.17:7779:27016",29,181,537,14,Muted);
        var start=a.Validate(184,70,()=>{
            if(FriendCode.LooksLike(code.Text)){
                var typed=code.Text.Trim();
                FriendCode.Parse(typed);
                if(friendStorageError){ManageFriends();return;}
                seeFavorites=false;paintFriends?.Invoke();
                if(!contacts.Book.Enabled)SocialSettings(typed,code.Clear);
                else if(!contacts.Connected||contacts.Incoming!=null||contacts.Outgoing!=null)OpenContacts();
                else AddContact(typed,code.Clear);
                return;
            }
            if(Busy())return;
            var link=PlayAddress.Parse(code.Text,friends);
            if(link.Full is {} invite){
                var local=preview?previewMods:GameRoot==null?[]:Workshop.Ready(GameRoot);
                var match=MatchReport.Compare(invite,installed,local,null,preview?installed!=null:null);
                friend=invite;
                if(!match.Ready){details=true;Draw();return;}
                AskJoin(link.Host,link.Game,link.Query,invite.Name,save:invite);
            }else AskJoin(link.Host,link.Game,link.Query,link.Host);
        });
        code.KeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Enter){e.Handled=true;start();}};
        var button=a.Panel(27,261,543,54);
        void ActionButton(){
            button.Children.Clear();
            bool add=FriendCode.LooksLike(code.Text);
            button.Action(add?L.S("Добавить друга"):L.S("Подключиться"),0,0,543,54,start,add?"add":"play",true,fs:17);
        }
        code.TextChanged+=(_,_)=>{addressDraft=FriendCode.LooksLike(code.Text)?"":code.Text;ActionButton();};
        ActionButton();
        a.Action(L.S("Открыть профиль"),27,326,260,44,ChooseInvite,"folder",false,true,Sub);
        a.Action(L.S("Все серверы"),311,326,259,44,Details,"grid",false,true,Sub);
        var b=view.Sheet(655,224,429,395);
        void UseFavorite(Together p){addressDraft=PlayAddress.Invite(p);code.Text=addressDraft;start();}
        paintFriends=()=>PaintContacts(b,UseFavorite);
        paintFriends();VpnStrip();
    }
}
