using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using static ArkLite.Ui;
namespace ArkLite;
internal sealed partial class Launcher
{
    void LoadHost()
    {
        if(ServerRoot is not {} selected){hostPlan=null;configuredRoot=null;return;}
        if(hostPlan!=null&&EqualRoot(configuredRoot,selected))return;
        configuredRoot=selected;
        if(preview){hostPlan=ServerPlan.Default;return;}
        var defaultPlan=GameSettings.FromGame(selected,EqualRoot(GameRoot,selected)?installed:null);
        (hostPlan,scriptHint)=LocalProfile.Suggest(selected,defaultPlan);
    }
    void KeepHost(ServerPlan plan)
    {
        if(hostPlan==null||hostPlan.Save!=plan.Save||hostPlan.Info.Map!=plan.Info.Map)scriptHint=null;
        hostPlan=plan.Checked();configuredRoot=ServerRoot;
        worlds.RemoveAll(w=>EqualRoot(w.Save,plan.Save)&&w.Info.Map==plan.Info.Map);
        worlds.Insert(0,hostPlan);if(worlds.Count>60)worlds.RemoveAt(60);
        Save2();
    }
    void ChooseServerRoot()
    {
        if(preview)return;
        var picker=new OpenFileDialog{Title=L.S("Выбери ShooterGameServer.exe"),Filter=L.S("Выделенный сервер ARK: Survival Evolved|ShooterGameServer.exe"),CheckFileExists=true};
        if(ServerRoot!=null)picker.InitialDirectory=Path.GetDirectoryName(GameSettings.Exe(ServerRoot))!;
        if(picker.ShowDialog(this)!=true)return;
        var root=Directory.GetParent(picker.FileName)?.Parent?.Parent?.Parent?.FullName;
        if(root==null||!EqualRoot(GameSettings.Exe(root),picker.FileName))throw new IOException(L.S(@"Нужна папка ShooterGame\Binaries\Win64 с ShooterGameServer.exe."));
        PathRules.RequireNtfs(root);PathRules.CheckNoLinks(picker.FileName);
        Question(L.S("Использовать эту установку?"),picker.FileName+L.S("\nБудет выбран другой сервер. Сохрани подходящий профиль и проверь, что это доверенный исполняемый файл ARK: Survival Evolved."),L.S("Выбрать сервер"),()=>{
            customRoot=EqualRoot(root,GameRoot)?null:root;hostPlan=null;pickedWorld=null;LoadHost();Save2();Draw();
        });
    }
    void HostView()
    {
        LoadHost();var plan=hostPlan;
        var root=ServerRoot;
        WorkspaceHero(L.S("ЛОКАЛЬНЫЙ ХОСТ"),L.S("Выделенный сервер"),L.S("Параметры мира, резервные копии и управление запуском."));
        if(root==null||plan==null||!preview&&!File.Exists(GameSettings.Exe(root))){
            view.Icon("rack",529,296,62,Mint);
            view.T(L.S("Укажи папку сервера"),22,391,W-44,27,Text,650,TextAlignment.Center);
            view.T(L.S("Выбери ShooterGameServer.exe из установленной игры или отдельной установки SteamCMD."),22,449,W-44,16,Sub,400,TextAlignment.Center);
            view.Action(L.S("Выбрать сервер"),417,520,286,53,ChooseServerRoot,"folder",true);
            view.Action(L.S("К установке игры"),417,589,286,46,()=>Go(Deck.Game,false),"download",false,true,Mint);return;
        }
        var c=view;
        var game=plan.Info;
        var status=!preview?LocalServer.Find(root):null;
        bool running=status!=null||preview&&previewServer;
        var left=c.Sheet(36,213,447,548);
        left.Scene(Worlds.Index(game.World.Depot),12,12,423,174,11);
        left.Box(12,12,423,174,"Transparent",11).Background=new LinearGradientBrush(B("#070D131B").Color,B("#F00D131B").Color,90);
        left.Box(25,24,145,31,"#D7112029",8);
        left.Dot(37,36,7,running?Mint:Gold);
        left.T(running?L.S("Процесс запущен"):L.S("Остановлен"),52,30,117,13,Text,600);
        left.T(game.World.Label,27,123,384,29,Text,700);
        left.T(game.Name,23,204,390,20,Text,650);
        left.T(game.Branch+"   ·   "+(game.Version.Length>0?game.Version:L.S("версия не указана"))+"   ·   "+(plan.NoBE?L.S("Без BattlEye"):L.S("Штатный запуск")),24,240,402,14,Sub);
        left.Icon("folder",24,276,19,Muted);
        left.T(plan.Save,51,273,367,15,Text,500).ToolTip=System.IO.Path.Combine(GameSettings.Saved(root),plan.Save);
        left.Rule(23,315,399);
        string[] group=[L.S("Игра"),L.S("Запрос"),L.S("Мест"),L.S("Модов")];
        int[] vals=[game.GamePort,game.QueryPort,plan.Slots,game.Mods.Length];
        for(int i=0;i<4;i++){
            left.T(group[i],24+i*105,332,82,13,Sub);
            left.T(vals[i].ToString(),24+i*105,353,88,19,Text,650);
        }
        if(!running)left.Action(L.S("Запустить сервер"),23,403,401,53,()=>ConfirmStart(false),"play",true,fs:17);
        else{
            left.Action(L.S("Перезапуск"),23,403,195,53,()=>ConfirmStart(true),"refresh",true);
            left.Action(L.S("Остановить"),229,403,195,53,()=>ConfirmStart(false,true),"stop",false,false,Danger);
        }
        left.Action(L.S("Профиль для друга"),23,472,401,50,()=>Share(plan),"share",false,true,Mint,16);
        int x=506;
        c.T(L.S("Управление"),x,212,272,22,Text,650);
        c.Action(L.S("Папка сервера"),806,207,174,40,ChooseServerRoot,"folder",false,true,Sub,14).ToolTip=root;
        c.Tool(L.S("Обновить статус"),"refresh",1028,208,50,40,Reload);
        void Row(int id,string name,string detail,string icon,Action action){
            int y=263+id*66;
            var f=c.Hit(name,x,y,578,57,action,Card,Line).Face();
            f.Icon(icon,15,16,24,id<3?Mint:"#9BC9F1");
            f.T(name,54,15,238,16,Text,600);
            f.T(detail,276,17,250,14,Sub,500,TextAlignment.Right);
            f.Icon("next",539,19,19,Muted);
        }
        Row(0,L.S("Миры и батники"),L.S("Загрузить профиль"),"maps",()=>ServerProfiles());
        Row(1,L.S("Настройки сервера"),L.S("Карта, слоты и порты"),"balance",()=>HostEdit(plan));
        Row(2,L.S("Рейты и разведение"),plan.RatesUnconfirmed?L.S("Сверь значения из INI"):L.F($"Опыт ×{plan.Rates.Xp:0.##}   ·   Сбор ×{plan.Rates.Harvest:0.##}"),"fast",()=>RateEditor(plan));
        Row(3,L.S("Моды сервера"),L.S("Порядок загрузки"),"package",()=>EditMods());
        Row(4,L.S("Копии миров"),Planning(root,plan.Save)?L.S("Каждые 30 минут"):L.S("Сохранить или вернуть"),"save",()=>{backupClient=false;pickedWorld=plan.Save;Backups();});
        Row(5,L.S("Консоль и игроки"),L.S("Лог, RCON и онлайн"),"console",()=>ConsoleView());
        Row(6,L.S("Защита"),L.S("Пароли и RCON"),"shield",SecurityDialog);
        var usage=c.T(L.S("Получаю состояние сервера…"),x,733,570,14,Sub);
        livePaint=m=>usage.Text=m.Servers==0?L.S("Процесс не запущен. Параметры применятся при старте."):
            L.F($"Все серверы на ПК  {m.Servers}      ·      CPU  {Percent(m.ServerCpu)}      ·      ОЗУ  {SizeText(m.ServerRam)}");
        if(load!=null)livePaint(load);
    }
    void StartedWorld(string root,ServerPlan plan)
    {
        var entry=new WorldStart(root,plan.Info.Map,plan.Save,DateTime.UtcNow);
        settings=settings with{Recent=PlayTarget.Local(root,entry.Map,entry.Save),RecentUtc=entry.Utc.Ticks,Started=(settings.Started??[]).Where(x=>x!=null&&
            !(EqualRoot(x.Root,root)&&x.Map==entry.Map&&EqualRoot(x.Save,entry.Save))).Prepend(entry).Take(100).ToArray()};
        KeepHost(plan);
    }
    string WorldActivity(string root,ServerPlan plan)
    {
        var stamp=(settings.Started??[]).FirstOrDefault(x=>x!=null&&EqualRoot(x.Root,root)&&
            x.Map==plan.Info.Map&&EqualRoot(x.Save,plan.Save))?.Utc;
        if(preview)stamp=DateTime.UtcNow.AddHours(-3);
        if(stamp.HasValue)return L.S("Запуск в ARK Lite · ")+stamp.Value.ToLocalTime().ToString("g");
        try{
            var ticks=Recovery.Inspect(root,plan.Save).LastUtc;
            if(ticks>0)return L.S("Сохранено · ")+new DateTime(ticks,DateTimeKind.Utc).ToLocalTime().ToString("g");
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException or Win32Exception){}
        return L.S("Пока нет запусков");
    }
    void ServerProfiles(int step=0)
    {
        if(ServerRoot is not {} root){NeedGame();return;}
        var bats=preview?new[]{"Start_TheIsland.bat","Extinction_Server.bat"}:
            LocalProfile.Scripts(root);
        var c=Dialog(L.S("Миры и батники"),866,684);
        c.Para(L.S("Выбери мир для следующего запуска. Из BAT читаются только параметры сервера, команды не выполняются."),30,71,799,58,15);
        int n=0;
        foreach(int index in Enumerable.Range(0,worlds.Count+bats.Length).Skip(step*4).Take(4)){
            int y=137+n++*98;
            if(index>=worlds.Count){
                string file=bats[index-worlds.Count];
                string name=Path.GetFileName(file);
                var bat=c.Hit(name,30,y,804,88,()=>{if(!preview)PreviewBat(file);},Card,Line).Face();
                bat.Icon("console",41,29,30,Muted);bat.T(name,126,16,599,16,Text,600).ToolTip=name;
                bat.T(L.S("Импорт параметров"),126,48,565,14,Sub);
                bat.Icon("next",758,35,18,Mint);continue;
            }
            var plan=worlds[index];
            bool chosen=hostPlan!=null&&EqualRoot(plan.Save,hostPlan.Save)&&plan.Info.Map==hostPlan.Info.Map;
            var row=c.Sheet(30,y,804,88);
            row.Scene(Worlds.Index(plan.Info.World.Depot),9,9,103,70,9);
            string title=plan.Info.Name+"   ·   "+plan.Info.World.Label;
            row.T(title,126,10,394,17,Text,650).ToolTip=title;
            row.T(plan.Save,126,35,394,14,Mint).ToolTip=plan.Save;
            row.T(WorldActivity(root,plan),126,56,394,13,Sub);
            row.Tool(L.S("Изменить"),"settings",528,22,47,45,()=>HostEdit(plan));
            row.Tool(L.S("Сохранения и копии"),"save",583,22,47,45,()=>{
                backupClient=false;pickedWorld=plan.Save;Backups();
            });
            row.Action(chosen?L.S("Выбран"):L.S("Выбрать"),641,22,148,45,()=>{
                if(!preview&&LocalServer.Find(root)!=null){
                    Info(L.S("Сервер запущен"),L.S("Перед сменой мира останови сервер."));return;
                }
                KeepHost(plan);Draw();
            },chosen?"check":"",!chosen).IsEnabled=!chosen;
        }
        c.Pager(step,worlds.Count+bats.Length,4,664,532,s=>ServerProfiles(s));
        c.Action(L.S("Выбрать BAT"),30,601,207,51,()=>{
            if(preview)return;
            var d=new OpenFileDialog{Title=L.S("Импорт параметров"),Filter=L.S("Пакетные файлы|*.bat;*.cmd"),CheckFileExists=true};
            if(d.ShowDialog(this)==true)PreviewBat(d.FileName);
        },"folder");
        c.Action(L.S("Новый профиль"),582,601,253,51,()=>{
            var fresh=preview?ServerPlan.Default:GameSettings.FromGame(root,EqualRoot(GameRoot,root)?installed:null);
            HostEdit(fresh with {Save="TheIsland_01"});
        },"add",true);
    }
    void PreviewBat(string file)
    {
        if(ServerRoot is not {} root)return;
        var parsed=BatReader.Read(file,GameSettings.FromGame(root,EqualRoot(root,GameRoot)?installed:null));
        HostEdit(parsed);
    }
    void HostEdit(ServerPlan plan)
    {
        var p=plan.Info;var c=Dialog(L.S("Профиль сервера"),880,713);
        c.T(L.S("Локальный профиль. Сохранение не запускает сервер."),31,70,808,15,Sub);
        var title=c.Field(L.S("Название"),p.Name,31,116,402,60);
        var map=c.SelectOne(L.S("Карта"),Worlds.All.Select(w=>w.Label).ToArray(),Array.IndexOf(Worlds.All,p.World),447,116,401);
        var save=c.Field(L.S("Папка в ShooterGame\\Saved"),plan.Save,31,202,402,80);
        var branchChoice=c.SelectOne(L.S("Ветка сервера"),["Pre-Aquatica",L.S("Основная")],p.Track==Branch.PreAquatica?0:1,447,202,162);
        var version=c.Field(L.S("Версия"),p.Version,621,202,102,22);
        var build=c.Field(L.S("Сборка"),p.Build==0?"":p.Build.ToString(),735,202,113,10);
        Widgets.AlignVersion(branchChoice,version,build);
        var slots=c.Field(L.S("Мест"),plan.Slots.ToString(),31,290,176,3);
        var port=c.Field(L.S("Порт игры"),p.GamePort.ToString(),221,290,199,5);
        var query=c.Field(L.S("Порт запроса"),p.QueryPort.ToString(),435,290,195,5);
        var rcon=c.Field(L.S("Порт RCON"),plan.ConsolePort.ToString(),644,290,204,5);
        var address=c.Field(L.S("Адрес для друзей · IP или DNS, можно заполнить позже"),p.Address,31,382,817,253);
        var nobattle=c.SelectOne(L.S("Режим сервера"),[L.S("Штатный запуск"),L.S("Без BattlEye")],plan.NoBE?1:0,31,470,304);
        c.Para(L.S("Версию и сборку можно оставить пустыми. Для смены ветки обнови файлы сервера."),354,489,491,69,14);
        c.Para(plan.Incomplete?L.S("Из BAT перенесены распознанные параметры. Проверь имя, папку и пароли в разделе «Защита». Сценарии и дополнительные команды пропущены."):
            L.S("Для нового мира укажи отдельную папку. Чтобы продолжить старый, оставь точное имя каталога и прежнюю карту."),31,563,812,62,14,plan.Incomplete?Gold:Sub);
        c.Action(L.S("Отмена"),31,633,176,50,Dismiss);
        c.Action(L.S("Сохранить профиль"),531,633,317,50,c.Validate(558,65,()=>{
            string branchName=branchChoice.SelectedIndex==0?"preaquatica":"public";
            if(!int.TryParse(slots.Text,out int count))throw new InvalidDataException(L.S("Число мест должно быть целым."));
            if(!uint.TryParse(build.Text.Trim()==""?"0":build.Text.Trim(),out uint number))throw new InvalidDataException(L.S("Проверь номер сборки."));
            var profile=p with{Name=title.Text.Trim(),Map=Worlds.All[map.SelectedIndex].Code,Address=address.Text,
                GamePort=Verified.Port(port.Text,true),QueryPort=Verified.Port(query.Text),Branch=branchName,
                Version=version.Text.Trim(),Build=number};
            var edited=plan with{Info=profile,Slots=count,Save=save.Text.Trim(),NoBE=nobattle.SelectedIndex==1,ConsolePort=Verified.Port(rcon.Text)};
            KeepHost(edited);Draw();
        }),"check",true);
    }
    void SecurityDialog()
    {
        if(ServerRoot is not {} root||hostPlan==null)return;
        var c=Dialog(L.S("Защита сервера"),760,629);
        c.Para(L.S("Пароли хранятся в обычном тексте в GameUserSettings.ini сервера и могут остаться в локальных копиях INI. Не передавай файлы настроек другим людям."),30,77,697,86,15,Gold);
        var admin=c.Secret(L.S("Новый пароль администратора"),30,190,342);
        var player=c.Secret(L.S("Новый пароль для входа"),386,190,344);
        c.T(L.S("Оставь поля пустыми для сохранения текущих паролей."),31,276,696,14,Sub);
        var rcon=c.SelectOne("RCON",[L.S("Выключен"),L.S("Включён")],!preview&&GameSettings.RconOn(root)?1:0,30,322,342);
        var port=c.Field(L.S("Порт RCON"),hostPlan.ConsolePort.ToString(),386,322,344,5);
        c.Para(L.S("ARK Lite подключается только через этот компьютер. Сам сервер может слушать сетевые интерфейсы. Закрой внешний доступ к RCON в брандмауэре. Лаунчер не меняет сеть и не открывает порты."),31,421,690,101,14.5,Sub);
        c.Action(L.S("Отмена"),30,546,176,51,Dismiss);
        c.Action(L.S("Записать в INI"),443,546,287,51,c.Validate(420,95,()=>{
            if(preview||Busy())return;
            var edited=(hostPlan with{ConsolePort=Verified.Port(port.Text)}).Checked();
            GameSettings.Security(root,admin.Password,player.Password,rcon.SelectedIndex==1,edited.ConsolePort);
            admin.Clear();player.Clear();KeepHost(edited);Draw();
            Info(L.S("Настройки сохранены"),L.S("Пароли и режим консоли применятся после запуска сервера. Профиль для друга не содержит паролей."));
        }),"shield",true);
    }
}
