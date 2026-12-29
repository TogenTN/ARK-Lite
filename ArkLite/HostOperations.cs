using System.Windows;
using System.Windows.Controls;
using static ArkLite.Ui;
namespace ArkLite;
internal sealed partial class Launcher
{
    void ConfirmStart(bool restart,bool stopOnly=false,bool play=false)
    {
        if(Busy()||hostPlan==null||ServerRoot is not {} root)return;
        var plan=hostPlan;bool stop=restart||stopOnly;
        var running=preview?null:LocalServer.Find(root);
        if(!preview&&stop!=(running!=null)){Draw();Info(L.S("Состояние изменилось"),L.S("Проверь, запущен ли сервер, и повтори действие."));return;}
        string? stamp=play&&!preview?LocalProfile.Stamp(root,plan):null;
        if(play&&stamp!=null&&settings.ApprovedStart==stamp){
            RunServer(root,plan,false,false,null,"",stamp);return;
        }
        if(play){QuickConsent(root,plan,stamp);return;}
        var c=Dialog(stopOnly?L.S("Остановить сервер?"):restart?L.S("Перезапустить сервер?"):L.S("Запустить сервер?"),782,stop?665:576);
        c.T(plan.Info.World.Label+"    ·    "+plan.Info.Branch+"    ·    "+plan.Save,31,73,716,17,Mint,600);
        c.T(GameSettings.Exe(root),31,111,721,14,Sub).ToolTip=GameSettings.Exe(root);
        PasswordBox? pw=null;
        if(stop){
            pw=c.Secret(L.S("Пароль локальной консоли RCON"),31,161,716);
            c.Para(L.S("С RCON отправятся SaveWorld и DoExit. Если ARK Lite сам открыл отдельную консоль, без пароля можно запросить Ctrl+C. В этом случае сохрани мир заранее. Процесс принудительно не завершается."),31,246,712,110,15,Gold);
        }
        int y=stop?363:168;
        if(stopOnly){
            c.Para(L.S("Сервер завершит сеанс всех игроков. Предупреди их заранее. Запрос на остановку нельзя отменить после отправки. При тайм-ауте проверь окно сервера."),31,y,714,140);
        }else{
            c.Para(L.F($"Игровой порт {plan.Info.GamePort}, запрос {plan.Info.QueryPort}, мест {plan.Slots}, модов {plan.Info.Mods.Length}. Опыт ×{plan.Rates.Xp:0.##}, приручение ×{plan.Rates.Tame:0.##}, сбор ×{plan.Rates.Harvest:0.##}."),31,y,716,65,15,Text);
            c.Para(L.S("Будет запущен указанный EXE. Лаунчер сделает копии изменяемых INI, применит рейты и список модов к общим настройкам WindowsServer. Если есть сохранение, перед запуском создаст копию выбранной папки."),31,y+67,715,110);
            if(!stop)c.Para(plan.Incomplete?L.S("Импорт BAT частичный. Скрипты, служебные команды и пароли из него не запускаются и не переносятся. Проверь защиту и совместимость мира."):
                L.S("Убедись, что путь ведёт к доверенному серверу и папка соответствует нужной карте. Загрузка карты может занять несколько минут."),31,371,711,85,15,Gold);
        }
        double bottom=stop?582:491;
        c.Action(L.S("Отмена"),31,bottom,183,52,Dismiss);
        c.Action(stopOnly?L.S("Остановить"):restart?L.S("Сохранить и перезапустить"):L.S("Применить и запустить"),398,bottom,350,52,()=>{
            if(preview)return;
            string secret=pw?.Password??"";pw?.Clear();
            RunServer(root,plan,restart,stopOnly,running,secret,stamp);
        },stopOnly?"stop":"play",true);
    }
    void QuickConsent(string root,ServerPlan plan,string? stamp)
    {
        var p=plan.Info;
        var c=Dialog(L.S("Запустить сервер?"),776,568);
        c.Scene(Worlds.Index(p.World.Depot),30,82,155,99);
        c.T(p.World.Label+"    ·    "+p.Branch,207,88,531,21,Text,650);
        c.T(plan.Save,207,125,531,16,Mint,600).ToolTip=plan.Save;
        c.T(L.F($"Мест — {plan.Slots}    ·    Модов — {p.Mods.Length}")+"     ·     "+p.GamePort+" / "+p.QueryPort,207,155,530,14,Sub);
        string exe=GameSettings.Exe(root);
        c.T(exe,31,202,710,14,Sub).ToolTip=exe;
        if(scriptHint!=null)c.T("BAT   ·   "+scriptHint,31,230,710,14,Mint,500).ToolTip=scriptHint;
        else c.T(L.F($"Опыт ×{plan.Rates.Xp:0.##}   ·   Сбор ×{plan.Rates.Harvest:0.##}"),31,230,708,14,Mint,500);
        c.Rule(31,270,714);
        c.Para(L.S("Сохраню копии мира и изменяемых INI, применю рейты и моды. Запущу EXE напрямую. Из BAT учитываются только знакомые параметры."),31,289,711,81,15,Text);
        c.Para(L.S("Подключение откроется через Steam. Сервер может быть виден другим игрокам. Для закрытой игры задай пароль в «Защите»."),31,381,710,85,15,Gold);
        c.Action(L.S("Отмена"),31,481,139,53,Dismiss);
        c.Action(L.S("Защита"),185,481,179,53,SecurityDialog,"shield",false,true,Mint);
        c.Action(L.S("Запустить и запомнить"),397,481,348,53,()=>{
            if(!preview&&stamp!=null&&!Busy())RunServer(root,plan,false,false,null,"",stamp);
        },"play",true);
    }
    void RunServer(string root,ServerPlan plan,bool restart,bool stopOnly,LocalServer? running,string secret,string? stamp)
    {
            var old=mine;var active=installed;string place=BackupFolder(root);
            WorldFolderInfo CheckLaunch(LocalServer? restarting){
                LocalServer.Preflight(root,plan,restarting);
                if(active!=null&&EqualRoot(root,active.Lib.Game)){
                    var actual=Installed.Read(active.Lib);
                    if(actual?.Complete!=true||actual.Branch!=plan.Info.Track||active.Lib.IsTransferring||
                       plan.Info.Version!=""&&plan.Info.Version!=actual.Version||plan.Info.Build!=0&&plan.Info.Build!=actual.Build)
                        throw new IOException(L.S("Установка Steam ещё не готова либо не совпадает с выбранной веткой и версией. Проверь профиль."));
                }
                var required=plan.Info.Mods.Except(Workshop.Ready(root)).ToArray();
                if(required.Length!=0)throw new IOException(L.S("В папке выделенного сервера не хватает установленных модов — ")+string.Join(", ",required.Take(12))+L.S(". Проверь папку Content\\Mods."));
                var present=Recovery.Inspect(root,plan.Save);
                if(present.Count>0){
                    if(Recovery.Archives(place).Sum(x=>x.Size)+present.Bytes>20L*Storage.GiB)throw new IOException(L.S("Лимит копий достигнут. Перенеси старые архивы перед запуском."));
                    Storage.RequireSpace(root,present.Bytes+(32L<<20),Storage.Reserve);
                }
                return present;
            }
            WorkTask(async job=>{
                if(stamp!=null&&stamp!=LocalProfile.Stamp(root,plan))throw new IOException(L.S("Состояние изменилось"));
                if(restart)CheckLaunch(running);
                job.Token.ThrowIfCancellationRequested();
                if(running!=null)await HostActions.Stop(running,old,plan.ConsolePort,secret,job,secret.Length>0?WorldWrite.Evolved(root,plan):null);
                job.Token.ThrowIfCancellationRequested();
                if(stopOnly)return ()=>{mine=null;activeWorld=null;Draw();Info(L.S("Сервер остановлен"),L.S("Процесс выделенного сервера завершился."));};
                if(CheckLaunch(null).Count>0){
                    Recovery.Create(root,plan.Save,place,job,Storage.Reserve);
                }
                job.Token.ThrowIfCancellationRequested();
                job.Report(new(L.S("Запускаю ")+plan.Info.World.Label,L.S("Сохраняю параметры и запускаю сервер.")),true);
                if(stamp!=null&&stamp!=LocalProfile.Stamp(root,plan))throw new IOException(L.S("Состояние изменилось"));
                GameSettings.WriteServer(root,plan);
                job.Token.ThrowIfCancellationRequested();
                var proc=LocalServer.Launch(root,plan);
                using var p=proc.Open();
                if(p.WaitForExit(1300))throw new IOException(L.S("Сервер завершился при старте. Проверь журнал игры."));
                if(stamp!=null)return ()=>{mine=proc;activeWorld=plan.Info;settings=settings with{ApprovedStart=stamp};StartedWorld(root,plan);Draw();EnterLocal(plan,proc);};
                return ()=>{mine=proc;activeWorld=plan.Info;StartedWorld(root,plan);Draw();Info(L.S("Процесс запущен"),L.S("Дождись загрузки карты. Готовность к подключению можно проверить в разделе «Консоль и игроки»."));};
            },false);
    }
    void ConsoleView(string? last=null)
    {
        if(hostPlan==null||ServerRoot is not {} root)return;
        var plan=hostPlan;var c=Dialog(L.S("Консоль и игроки"),919,706);
        var server=preview?null:LocalServer.Find(root);
        c.T((server==null&&!preview?L.S("Сервер остановлен"):L.S("Локальный сервер"))+"    ·    "+plan.Info.World.Label+"    ·    RCON "+plan.ConsolePort,31,69,849,15,Sub,600);
        string log=last??(preview?L.S("Проверка интерфейса консоли."):string.Join("\n",LocalServer.Log(root)));
        var scroll=new TextBox{IsReadOnly=true,AcceptsReturn=true,IsUndoEnabled=false,TextWrapping=TextWrapping.Wrap,
            BorderBrush=B(Line),Background=B("#0A1119"),Foreground=B("#D3E9E7"),Padding=new Thickness(15),FontFamily=new("Consolas"),FontSize=14,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            Text=log.Length==0?L.S("В журнале пока нет записей."):log};
        c.At(scroll,31,113,857,213);scroll.Loaded+=(_,_)=>scroll.ScrollToEnd();
        c.Action(L.S("Обновить лог"),31,344,172,45,()=>ConsoleView(),"refresh");
        c.Action(L.S("Онлайн и пинг"),218,344,205,45,()=>{
            WorkTask(async j=>{
                var info=await ServerQuery.One("127.0.0.1",plan.Info.QueryPort,true,j.Token);
                return ()=>ConsoleView(FormatStatus(info));
            },false);
        },"online");
        var pass=c.Secret(L.S("Пароль RCON · только для этого запроса"),31,414,391);
        var command=c.Field(L.S("Команда"),"ListPlayers",440,414,448,320);
        void Run(string text){
            if(preview)return;
            if(server==null){Info(L.S("Сервер не запущен"),L.S("Сначала открой сервер из выбранной папки."));return;}
            string value=ConsoleRcon.Allowed(text);string password=pass.Password;pass.Clear();
            WorkTask(async j=>{
                var response=await ConsoleRcon.Send(server,plan.ConsolePort,password,value,j.Token);
                return ()=>ConsoleView(response.Length==0?L.S("Команда отправлена. Сервер не вернул текст."):response);
            },false);
        }
        c.Action(L.S("Игроки"),498,344,173,45,()=>Run("ListPlayers"),"people");
        c.Action(L.S("Сохранить мир"),685,344,203,45,()=>Run("SaveWorld"),"save");
        c.Para(L.S("Команды RCON доступны для выбранного сервера на этом ПК. Разрешены ListPlayers, SaveWorld, GetChat, GetGameLog, Broadcast и ServerChat. Доступ к сети не требуется для чтения журнала."),31,511,853,83,14,Sub);
        c.Action(L.S("Закрыть консоль"),31,620,238,53,Dismiss);
        c.Action(L.S("Управление миром"),282,620,295,53,()=>AdminPanel(),"settings",false,true,Mint);
        c.Action(L.S("Отправить команду"),590,620,298,53,()=>Run(command.Text),"console",true);
    }
    static string FormatStatus(ServerView info)=>L.F($"{info.Name}  ·  {info.Map}  ·  {info.Ping} мс\nИгроков  {info.Online} / {info.Slots}    ·    Версия из ответа  {info.Version}\n")+
        (info.People.Length>0?string.Join("\n",info.People):info.Online==0?L.S("Игроков нет."):L.S("Сервер не предоставил имена."));
}
