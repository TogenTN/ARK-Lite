using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using static ArkLite.Ui;
namespace ArkLite;
internal sealed partial class Launcher
{
    readonly Dictionary<string,ServerView> pinged=new(StringComparer.OrdinalIgnoreCase);
    List<Listing> directory=[];
    void FriendsView()
    {
        WorkspaceHero("ARK LITE   /   TOGETHER",L.S("Игра с друзьями"),L.S("Один профиль для общей карты, версии, модов и подключения."));
        var c=view;
        if(friend==null){
            var a=c.Sheet(36,220,595,363);
            a.Scene(1,12,12,571,339,11);a.Box(12,12,571,339,"Transparent",11).Background=new LinearGradientBrush(B("#2413222C").Color,B("#F508121F").Color,90);
            a.T(L.S("Получил приглашение?"),34,143,515,28,Text,700);
            a.Para(L.S("Перетащи файл .arklite в окно или выбери его на диске. Лаунчер сверит профиль с твоей игрой."),36,195,504,79,16,"#D8E6ED");
            a.Action(L.S("Открыть профиль"),35,274,242,52,()=>ChooseInvite(),"folder",true);
            var b=c.Sheet(653,220,431,363);
            b.Icon("share",24,27,32,Mint);b.T(L.S("Я открываю сервер"),23,78,375,24,Text,700);
            b.Para(L.S("Подготовь приглашение из своего профиля. В него войдут адрес, порты, версия игры, карта и ID модов."),24,128,376,115,16);
            b.Action(L.S("Создать приглашение"),24,275,380,52,()=>StartInvite(),"share");
            c.Tile(L.S("Добавить сервер"),L.S("Через IP или доменное имя"),"add",36,607,512,137,()=>ManualInvite());
            c.Tile(L.S("Браузер серверов"),L.S("Избранное и каталог Steam"),"online",567,607,517,137,()=>Browse(0,false),"#87C2F5");
            return;
        }
        var p=friend;
        var island=p.World;
        var local=preview?previewMods:GameRoot==null?[]:Workshop.Ready(GameRoot);
        var own=hostPlan?.Info;
        var expectedOrder=own?.AddressKey==p.AddressKey&&own.GamePort==p.GamePort?own.Mods:null;
        var status=MatchReport.Compare(p,installed,local,expectedOrder,preview?installed!=null:null);
        var required=p.Required(mode);
        var checks=ModCheck.Compare(p.Mods,modList,descriptions);
        var f=c.Sheet(36,211,453,467);
        f.Scene(Worlds.Index(island.Depot),12,12,429,197,11);
        f.Box(12,12,429,197,"Transparent",11).Background=new LinearGradientBrush(B("#1009121B").Color,B("#FC0B151F").Color,90);
        f.Box(26,26,145,30,"#CB091823",7);f.Icon("maps",36,32,18,Mint);
        f.T(island.Label,62,31,105,14,Text,600);
        f.T(p.Name,27,145,396,27,Text,700);
        f.T(p.AddressKey,24,229,351,16,Text,600).ToolTip=p.AddressKey;
        var copy=f.Tool(L.S("Скопировать адрес"),"copy",375,222,49,38,()=>{if(!preview)Clipboard.SetText(p.AddressKey);});
        copy.ToolTip=L.S("Адрес для избранного Steam");
        pinged.TryGetValue(p.AddressKey,out var check);
        f.Dot(26,277,8,check==null?Muted:Mint);
        f.T(check==null?L.S("Доступность ещё не проверена"):L.F($"{check.Online} / {check.Slots} игроков    ·    {check.Ping} мс    ·    {check.Map}"),45,270,375,15,check==null?Sub:Mint,600);
        f.Rule(24,309,405);
        f.Action(L.S("Проверить сервер"),19,325,211,42,()=>Ping(p.Address,p.QueryPort,()=>Draw()),"pulse",false,true,Mint);
        f.Action(L.S("Изменить"),271,325,156,42,()=>ManualInvite(p),"balance",false,true,Sub);
        f.Action(L.S("Играть с другом"),24,389,404,54,()=>Join(p,status,checks,check),"play",true,fs:17);
        var right=c.Sheet(510,211,574,467);
        right.T(L.S("Готовность игры"),22,17,406,21,Text,650);
        right.Tool(L.S("Проверить установку"),"refresh",500,13,51,41,()=>{if(!preview){modsRead=false;Reload();}});
        void Row(int y,string title,string description,bool ok,Action next)
        {
            var r=right.Hit(title,15,y,544,72,next).Face();
            r.Dot(9,19,30,ok?Deep:"#493427");r.Icon(ok?"check":"info",15,25,18,ok?Mint:Gold,2.3);
            r.T(title,54,8,426,16,Text,650);r.T(description,54,35,448,14,Sub);
            r.Icon("next",506,25,19,Muted);
        }
        void Setup()=>ApplyInvite(p);
        Row(65,L.S("Версия игры"),p.Branch+(p.Version.Length>0?"  ·  "+p.Version:"")+(p.Build!=0?L.S("  ·  сборка ")+p.Build:""),status.VersionOk,Setup);
        Row(143,L.S("Карта сервера"),island.Label+(status.MapOk?L.S("  ·  установлена"):L.S("  ·  нужна установка")),status.MapOk,Setup);
        Row(221,L.S("Моды для игры"),!status.OrderOk?L.S("Набор или порядок отличается от профиля хоста"):p.Mods.Length==0?L.S("Моды не указаны"):L.F($"Нужно {p.Mods.Length}   ·   Отсутствует {status.Missing.Length}   ·   Связей вне набора {checks.Needs.Length}"),
            status.OrderOk&&status.Missing.Length==0&&checks.Needs.Length+checks.Wrong.Length+checks.Outdated.Length==0,()=>ModsPage(true));
        right.Rule(23,306,528);
        right.T(L.S("База и карта после сжатия"),24,324,333,15,Sub);
        right.T("≈ "+Catalog.GiB(required.Estimate),352,321,196,19,Text,650,TextAlignment.Right);
        right.T(L.S("Без модов  ·  ")+mode.Label(),24,352,523,13,Muted);
        right.Action(L.S("Подготовить игру"),24,389,526,54,Setup,"download");
        c.Action(L.S("Открыть профиль"),36,702,213,52,()=>ChooseInvite(),"folder");
        c.Action(L.S("Добавить сервер"),261,702,219,52,()=>ManualInvite(),"add");
        c.Action(L.S("Избранное"),492,702,177,52,()=>Browse(0,false),"online");
        c.Action(L.S("Поделиться профилем"),763,702,320,52,()=>SaveInvite(p),"share",false,true,Mint);
    }
    void ApplyInvite(Together p)
    {
        var req=p.Required(mode);
        Question(L.S("Подготовить игру для сервера?"),p.Name+"   ·   "+p.Branch+"   ·   "+p.World.Label+L.S("\nОткроется раздел установки. Уже установленные совместимые карты сохранятся в выборе. Подтверди нужные версию и DLC в Steam. Моды устанавливаются отдельно через Мастерскую."),L.S("Перейти к установке"),()=>{
            branch=req.Branch;staged=false;selection.Clear();selection.UnionWith(req.Depots);
            if(installed!=null)selection.UnionWith(Catalog.Packs.Where(x=>x.Supports(branch)&&installed.Depots.ContainsKey(x.Depot)).Select(x=>x.Depot));
            Go(Deck.Game,false,true);
        });
    }
    void Join(Together p,MatchReport status,ModCheck mods,ServerView? check)
    {
        if(!status.Installed||!status.VersionOk||!status.MapOk){ApplyInvite(p);return;}
        if(status.Missing.Length>0||mods.Wrong.Length>0){
            Info(L.S("Проверь моды"),L.S("Есть отсутствующие моды или моды другой игры. Подпишись на нужные моды, дождись загрузки в Steam и открой ARK для установки. Затем обнови список."),()=>ModsPage(true),L.S("Открыть моды"));return;
        }
        string warning=check!=null&&Worlds.Find(check.Map) is World seen&&seen.Code!=p.World.Code?L.S("Сейчас сервер сообщает другую карту — ")+seen.Label+". ":
            !status.OrderOk?L.S("Моды отличаются от локального профиля хоста. "):
            mods.Needs.Length>0?L.S("Проверь связи модов в Мастерской. "):
            mods.Outdated.Length>0?L.S("Для части модов есть обновления. "):"";
        AskJoin(p.Address,p.GamePort,p.QueryPort,p.Name,warning,profile:p);
    }
    void AskJoin(string host,int port,int query,string name,string warning="",Together? save=null,Together? profile=null,ServerPlan? local=null)
    {
        if(Busy())return;
        if(!preview&&(installed?.Complete!=true||installed.Lib.IsTransferring)){NeedGame();return;}
        var c=Dialog(L.S("Подключение через Steam"),713,445);
        c.T(name,31,76,648,20,Text,650);c.T(host+":"+query,31,113,650,16,Mint,600);
        c.Para(warning+L.S("Подключайся только к знакомым серверам. Пароль при необходимости вводи в игре. Если Steam не подключит автоматически, открой в игре консоль и вставь команду ниже."),31,165,650,114,15,Sub);
        string cmd=Listing.ConsoleJoin(host,port);
        c.T(cmd,32,286,425,16,Text,600).ToolTip=cmd;
        Button? copy=null;copy=c.Action(L.S("Копировать"),472,273,207,48,()=>NotifyCopy(cmd,copy!),"copy",false,true,Mint);
        c.Action(L.S("Отмена"),31,361,182,51,Dismiss);
        c.Action(L.S("Подключиться"),382,361,300,51,()=>{
            if(Busy())return;
            BeforeGame((profile??save??local?.Info)?.Mods,()=>{
                if(!preview)SteamFiles.Open(Listing.Steam(host,query));
                if(save!=null){
                    friends.RemoveAll(v=>v.AddressKey==save.AddressKey);
                    friends.Insert(0,save);if(friends.Count>100)friends.RemoveAt(100);
                    friend=save;addressDraft="";
                }
                if(local!=null&&ServerRoot is {} root)settings=settings with{Recent=PlayTarget.Local(root,local.Info.Map,local.Save),RecentUtc=DateTime.UtcNow.Ticks};
                else if(host!="127.0.0.1")settings=settings with{Recent=PlayTarget.Remote(host,port,query,name),RecentUtc=DateTime.UtcNow.Ticks};
                Save2();Draw();
            });
        },"play",true);
    }
    void InstallFavorite(Together p,Together? old=null)
    {
        p=p.Checked();
        friends.RemoveAll(x=>x.AddressKey==p.AddressKey||x.AddressKey==old?.AddressKey);
        friends.Insert(0,p);if(friends.Count>100)friends.RemoveAt(100);
        friend=p;Save2();details=true;page=Deck.Friends;modsRead=false;Draw();
    }
    void ChooseInvite()
    {
        if(preview)return;
        var d=new OpenFileDialog{Title=L.S("Открыть профиль друга"),Filter=L.S("Профиль ARK Lite|*.arklite"),CheckFileExists=true};
        if(d.ShowDialog(this)==true)Receive(d.FileName);
    }
    void Receive(string path)
    {
        try{
            var p=Together.Import(path);
            Question(L.S("Открыть приглашение?"),p.Name+"   ·   "+p.AddressKey+"\n"+p.World.Label+"   ·   "+p.Branch+"   "+p.Version+L.S("   ·   Модов ")+p.Mods.Length+
                L.S("\nПрофиль будет добавлен в избранное. Подключение, установка игры и подписки потребуют отдельных действий."),L.S("Проверить профиль"),()=>InstallFavorite(p));
        }catch(Exception ex){Fault(ex);}
    }
    void StartInvite()
    {
        if(ServerRoot==null){ManualInvite(null,true);return;}
        LoadHost();Share(hostPlan!);
    }
    void Share(ServerPlan plan)=>ManualInvite(plan.Info,true);
    void SaveInvite(Together p)
    {
        if(preview)return;
        var checkedInfo=p.Checked();
        var d=new SaveFileDialog{Title=L.S("Сохранить файл приглашения"),DefaultExt=".arklite",AddExtension=true,Filter=L.S("Профиль ARK Lite|*.arklite"),FileName=checkedInfo.Map+".arklite",OverwritePrompt=true};
        if(d.ShowDialog(this)!=true)return;
        checkedInfo.Export(d.FileName);
        Info(L.S("Профиль сохранён"),L.S("Передай этот файл другу. Ему нужно открыть «Вместе» и выбрать файл или перетащить его на окно лаунчера.\n")+d.FileName);
    }
    void ManualInvite(Together? source=null,bool share=false)
    {
        var p=source??Together.Create();
        var c=Dialog(share?L.S("Приглашение для друга"):source==null?L.S("Добавить сервер"):L.S("Свойства сервера"),846,713);
        c.T(share?L.S("В файле будут только параметры ниже, без паролей и путей."):L.S("Для поиска по адресу укажи игровой порт и порт запроса Steam."),31,72,774,15,Sub);
        var name=c.Field(L.S("Название"),p.Name,31,120,375,60);
        var ip=c.Field(L.S("IPv4 или DNS для подключения"),p.Address,420,120,394,253);
        var port=c.Field(L.S("Порт игры"),p.GamePort.ToString(),31,211,175,5);
        var query=c.Field(L.S("Порт запроса"),p.QueryPort.ToString(),220,211,186,5);
        var map=c.SelectOne(L.S("Карта"),Worlds.All.Select(w=>w.Label).ToArray(),Array.IndexOf(Worlds.All,p.World),420,211,394);
        var branchBox=c.SelectOne(L.S("Ветка"),["Pre-Aquatica",L.S("Основная")],p.Track==Branch.PreAquatica?0:1,31,301,375);
        var ver=c.Field(L.S("Версия игры"),p.Version,420,301,190,22);
        var build=c.Field(L.S("Сборка · по желанию"),p.Build==0?"":p.Build.ToString(),624,301,190,10);
        Widgets.AlignVersion(branchBox,ver,build);
        var mods=c.Field(L.S("ID модов по порядку · через запятую"),string.Join(", ",p.Mods),31,391,783,4800,true);
        c.Para(L.S("Для игры через интернет укажи доступный другу адрес. Локальные адреса подходят для одной сети или VPN. Этот файл не открывает порты и не передаёт пароли."),31,532,778,76,14.5,Gold);
        c.Action(L.S("Отмена"),31,632,171,51,Dismiss);
        c.Action(share?L.S("Сохранить .arklite"):L.S("Добавить в избранное"),480,632,334,51,c.Validate(522,83,()=>{
            if(!uint.TryParse(build.Text.Trim()==""?"0":build.Text.Trim(),out uint number))throw new InvalidDataException(L.S("Проверь номер сборки."));
            var profile=(p with {Name=name.Text.Trim(),Address=ip.Text.Trim(),GamePort=Verified.Port(port.Text,true),QueryPort=Verified.Port(query.Text),Map=Worlds.All[map.SelectedIndex].Code,
                Branch=branchBox.SelectedIndex==0?"preaquatica":"public",Version=ver.Text.Trim(),Build=number,Mods=Verified.Mods(mods.Text)}).Checked();
            if(share)SaveInvite(profile);else InstallFavorite(profile,source);
        }),share?"share":"check",true);
    }
    void Ping(string host,int port,Action back)
    {
        WorkTask(async job=>{
            job.Report(new(L.S("Проверяю сервер"),host+":"+port+L.S("  ·  Запрашиваю карту и онлайн.")),true);
            var info=await ServerQuery.One(host,port,true,job.Token);
            return ()=>{pinged[host+":"+port]=info;Info(L.S("Ответ сервера"),FormatStatus(info),back);};
        },false);
    }
    void SteamDirectory()
    {
        Question(L.S("Каталог через Steam Guard"),L.S("Для встроенного каталога Steam требует авторизацию. Проверь название устройства в приложении Steam. Сеанс завершится после запроса списка. Можно воспользоваться штатным браузером Steam или ввести адрес вручную."),L.S("Продолжить с QR-кодом"),()=>{
            WorkTask(async j=>{
                await using var session=await SteamSession.OpenAsync(s=>Dispatcher.InvokeAsync(()=>{if(current==j)QR(s);}),msg=>j.Report(new(L.S("Каталог Steam"),msg),true),j.Token);
                var entries=await session.BrowserAsync(j.Token);
                return ()=>{directory=entries;Browse(0,true);};
            },false);
        },()=>Browse(0,true));
    }
    void Browse(int step,bool online,string filter="")
    {
        var c=Dialog(L.S("Браузер серверов"),970,725);
        Switch(c,30,78,427,L.S("Избранное"),L.S("Каталог Steam"),online,v=>Browse(0,v));
        var search=c.Field("",filter,486,79,322,70);search.ToolTip=L.S("Поиск по адресу, имени или карте");
        c.Action(L.S("Поиск"),819,78,121,44,()=>Browse(0,online,search.Text.Trim()),"scan");
        search.KeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Enter)Browse(0,online,search.Text.Trim());};
        var sources=online?directory:friends.Select(f=>new Listing(f.Address,f.GamePort,f.QueryPort,new(f.Name,f.World.Label,0,0,null,f.Version,[],false))).ToList();
        var shown=sources.Where(r=>(r.Details.Name+" "+r.Key+" "+r.Details.Map).Contains(filter,StringComparison.OrdinalIgnoreCase)).ToArray();
        c.T(L.S("Название и адрес"),39,151,382,14,Sub,600);c.T(L.S("Карта"),445,151,139,14,Sub,600);c.T(L.S("Онлайн"),613,151,93,14,Sub,600);c.T(L.S("Пинг"),718,151,83,14,Sub,600);
        int n=0;
        foreach(var entry in shown.Skip(6*step).Take(6)){
            var e=entry;var data=pinged.GetValueOrDefault(e.Key)??e.Details;
            int y=186+n*61;n++;
            var row=c.Hit(e.Key,30,y,910,55,()=>{
                if(!online){var matched=friends.First(f=>f.AddressKey==e.Key);InstallFavorite(matched);}
                else AskJoin(e.Host,e.Port,e.Query,data.Name);
            },n%2==0?"Transparent":Card).Face();
            row.T(e.Details.Name,11,4,374,16,Text,600);row.T(e.Key,11,29,370,13,Sub);
            row.T(data.Map,415,16,154,14,Text,600);
            row.T(data.Slots==0?"—":data.Online+" / "+data.Slots,584,16,89,14,Text);
            row.T(data.Ping==null?"—":data.Ping+L.S(" мс"),688,16,100,14,Mint);
            c.Tool(L.S("Пинг ")+e.Key,"pulse",819,y+6,49,42,()=>Ping(e.Host,e.Query,()=>Browse(step,online,filter))).ToolTip=L.S("Обновить статус");
            if(!online)c.Tool(L.S("Убрать из избранного"),"close",884,y+6,45,42,()=>{
                Question(L.S("Убрать сервер из избранного?"),e.Details.Name+L.S("\nНа установку и мир это не повлияет."),L.S("Убрать"),()=>{
                    if(settings.Recent is {Host:not null} r&&r.Host+":"+r.Query==e.Key)settings=settings with{Recent=null};
                    friends.RemoveAll(f=>f.AddressKey==e.Key);if(friend?.AddressKey==e.Key)friend=friends.FirstOrDefault();Save2();Draw();Browse(0,false);
                },()=>Browse(step,online,filter));
            });
            else c.Tool(L.S("Добавить в список"),"add",884,y+6,45,42,()=>ManualInvite(Together.Create(e.Host) with{Map=Worlds.Find(data.Map)?.Code??"TheIsland",GamePort=e.Port,QueryPort=e.Query,Version="",Branch="public"}));
        }
        if(shown.Length==0){
            c.Icon("online",453,247,59,Mint);
            c.T(filter!=""?L.S("Совпадений нет"):online?L.S("Каталог запрашивается по кнопке"):L.S("Добавь первый сервер"),29,333,910,24,Text,650,TextAlignment.Center);
            c.T(online?L.S("Для встроенного каталога нужен вход. Можно открыть список в клиенте Steam."):L.S("Открой файл .arklite или введи адрес и порты."),30,386,910,15,Sub,400,TextAlignment.Center);
        }
        c.T(L.S("Найдено  ")+shown.Length+L.S("    ·    Нажми значок пульса для запроса онлайна и пинга."),31,576,701,14,Sub);
        c.Pager(step,shown.Length,6,770,566,s=>Browse(s,online,filter));
        c.Rule(30,615,910);
        c.Action(L.S("Ввести адрес"),30,642,211,52,()=>ManualInvite(),"add");
        c.Action(L.S("Список в клиенте Steam"),256,642,280,52,()=>{if(!preview)SteamFiles.Open("steam://open/servers");},"external");
        if(online)c.Action(L.S("Каталог по QR-коду"),639,642,300,52,SteamDirectory,"qr",true);
        else c.Action(L.S("Открыть профиль"),639,642,300,52,ChooseInvite,"folder",true);
    }
}
