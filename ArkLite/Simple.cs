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
                Hero();
                if(home&&installed!=null&&(preview||installed.Complete))SimpleHome(installed);
                else if(home)MyGame();
                else SimpleInstall();
                break;
        }
    }
    void SimpleHome(Installed game)
    {
        void InviteCard(double x,int biome,string title,string caption,string icon,Deck target)
        {
            var f=view.Hit(title,x,371,513,192,()=>Go(target),Card,Line).Face();
            f.Scene(biome,1,1,511,190,13);
            f.Box(1,1,511,190,"Transparent",13).Background=new LinearGradientBrush(B("#1608161B").Color,B("#F607141E").Color,90);
            f.Box(21,20,42,42,"#DC10212E",11);
            f.Icon(icon,30,29,24,Mint);
            f.T(title,22,95,415,25,Text,700);
            f.T(caption,23,138,420,15,"#D2E5ED",500);
            f.Icon("arrow",458,123,25,Text,2.2);
        }
        var config=InstalledSelection(game);
        string branchLabel=game.Version.Length>0 ? L.F($"Версия {game.Version}") : game.Branch?.Label() ?? game.BranchId;
        view.Dot(40,338,9,Mint);
        view.T(branchLabel,61,329,UnreadCrash?320:624,16,Sub,600).ToolTip=game.BranchId;
        if(UnreadCrash)view.Action(L.S("Почему вылетела игра?"),388,317,386,45,Diagnostics,"info",false,true,Gold);
        if(!UnreadCrash)view.Action(L.S("Моды Steam"),649,314,190,52,()=>ModsPage(),"package",false,true,Sub);
        view.Action(L.S("Карты и версия"),850,314,233,52,()=>Go(Deck.Game,false,true),"maps",false,true,Sub);
        InviteCard(36,0,L.S("Мой сервер"),L.S("Открыть мир для друзей"),"rack",Deck.Host);
        InviteCard(571,6,L.S("К другу"),L.S("По приглашению или адресу"),"people",Deck.Friends);
        var c=view.Sheet(36,583,1048,158);
        var last=scan?.Used??LastFor(game);
        var resume=Resuming(game);
        c.Icon("disk",24,21,21,Mint);
        var latestScan=lastInventory?.Samples.FirstOrDefault();
        bool fresh=latestScan!=null&&latestScan.SameGame(game.Build,preview?0:LogStamp(game.Lib));
        if(fresh&&latestScan!=null){
            c.T(L.S("На диске")+"  ·  "+latestScan.Utc.ToLocalTime().ToString("g",L.Culture),55,19,291,15,Sub,550);
            c.T(Catalog.SimpleSize(latestScan.Disk),22,43,317,30,Text,700);
            double percent=latestScan.Plain>0?100d*latestScan.Saved/latestScan.Plain:0;
            c.T(L.F($"Экономия {Catalog.SimpleSize(latestScan.Saved)} · {percent:0.#}%"),25,88,330,15,Mint,600);
        }else{
            c.T(last.HasValue?L.S("Игра по последней проверке"):L.S("Прогноз после сжатия"),55,19,301,15,Sub,550);
            c.T("≈ "+Catalog.SimpleSize(last??config.Estimate),22,43,317,30,Text,700);
        }
        if(!fresh&&last is long used && game.Raw>used && used>=0){
            var saved=game.Raw-used;
            c.T(L.F($"Экономия {Catalog.SimpleSize(saved)} · {100d*saved/game.Raw:0.#}%"),25,88,330,15,Mint,600);
        }
        c.Action(L.S("Измерить папку"),16,111,209,37,()=>MeasureFolder(game),"scan",false,true,Sub,14);
        if(lastInventory is {Samples.Length:>0} savedLog)
            c.Action(L.S("История"),224,111,121,37,()=>HistoryView(savedLog,Dismiss),"",false,true,Mint,14);
        c.Box(358,24,1,110,Line,0);
        c.T(L.S("Режим сжатия"),390,24,272,15,Sub);
        c.T(mode.Label(),389,50,270,22,Text,650);
        c.Action(L.S("Все параметры"),379,90,201,44,Details,"balance",false,true,Mint);
        c.Action(folded?L.S("Показать прогресс"):resume?L.S("Продолжить сжатие"):L.S("Проверить и сжать"),697,48,323,60,()=>{
            if(Busy())return;
            if(scan==null)Analyze(nextPack:true);else ConfirmMaintenance(false);
        },folded?"pulse":"max",true,fs:17);
        SteamNotice();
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
        a.Action(L.S("Выбрать карты"),26,251,213,56,Maps,"maps");
        a.Action(L.S("Версия игры"),253,251,229,56,Details,"balance");
        var b=view.Sheet(566,388,518,365);
        b.T(L.S("Прогноз после сжатия"),26,21,460,15,Sub);
        b.T("≈ "+Catalog.SimpleSize(cfg.Estimate),23,47,276,34,Text,700);
        b.Action(mode.Label(),302,43,190,50,Details,"max",false,true,Mint);
        Switch(b,25,118,467,L.S("Через Steam"),L.S("Сразу сжимать"),staged,x=>{staged=x;Draw();});
        b.Para(staged?L.S("Каждый готовый файл проверяется и по возможности сжимается. Вход по QR-коду Steam Guard."):L.S("Steam установит игру целиком. Затем ARK Lite сожмёт её файлы."),27,181,460,68,15,Sub);
        b.Action(client==null?L.S("Установить Steam"):staged?ResumeAvailable?L.S("Продолжить загрузку"):L.S("Скачивать и сразу сжимать"):L.S("Установить через Steam"),25,251,467,56,StartChoice,staged?"qr":"download",true,fs:17);
        b.T((library?.Short??"—")+"    ·    "+Catalog.SimpleSize(FreeSelected)+" "+L.S("свободно"),23,319,471,14,Sub,500,TextAlignment.Center);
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
        a.Dot(39,38,8,running?Mint:Gold);a.T(running?L.S("Процесс запущен"):L.S("Остановлен"),56,31,141,14,Text,600);
        a.T(p.World.Label,27,148,478,31,Text,700);
        a.T(plan.Save,29,199,477,16,"#D6E7EE",500).ToolTip=scriptHint??plan.Save;
        a.Action(running?L.S("Войти в мир"):L.S("Запустить и играть"),24,278,494,55,()=>{if(running)EnterLocal(plan);else QuickStart();},"play",true,fs:18);
        if(running){
            a.Action(L.S("Управление миром"),24,341,244,41,()=>AdminPanel(),"settings",false,true,Mint);
            a.Action(L.S("Остановить сервер"),274,341,244,41,()=>ConfirmStart(false,true),"stop",false,true,Danger);
        }
        else a.Action(L.S("Сменить мир"),132,341,280,41,()=>ServerProfiles(),"maps",false,true,Sub);
        var b=view.Sheet(598,224,486,395);
        b.T(p.Name,26,22,432,23,Text,700).ToolTip=p.Name;
        b.T(L.F($"Мест — {plan.Slots}    ·    Модов — {p.Mods.Length}"),27,64,428,15,Sub);
        b.Rule(24,110,434);
        void Option(int y,string title,string icon,string note,Action action){
            var f=b.Hit(title,13,y,460,78,action).Face();
            f.Icon(icon,12,24,25,Mint);
            f.T(title,53,8,356,17,Text,650);f.T(note,53,39,356,14,Sub);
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
