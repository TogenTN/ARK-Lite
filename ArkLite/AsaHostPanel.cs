using System.Windows.Controls;
using static ArkLite.Ui;
namespace ArkLite;
internal sealed partial class Launcher
{
    LocalServer? launchedAsa;
    void AsaHost(AsaList list)
    {
        if(preview){AsaHostView(list,new(list.Game.Lib,4,27640054,27640054,false,true),AsaProfile.Initial);return;}
        var host=AsaServer.Find(SteamFiles.Libraries(SteamFiles.Root()));
        if(host is {Ready:true}&&AsaWorlds.Interrupted(host.Lib,true) is {} pending){AsaResumeWorld(list,pending);return;}
        AsaHostView(list,host,AsaProfile.Load(list.Game));
    }
    void AsaHostView(AsaList list,AsaServer? host,AsaProfile profile,bool mockRunning=false,bool justSaved=false)
    {
        void Back(){if(AsaLanding)Dismiss();else AsaHome(list);}
        void Return(AsaProfile item)=>AsaHostView(list,host,item,mockRunning);
        var running=preview?(mockRunning?new LocalServer(42,0,""):null):host?.Running();
        var c=Dialog(L.S("Локальный сервер")+"   ·   Ascended",936,614,Back);
        var banner=c.Panel(30,77,876,109);
        var name=c.Field(L.S("Название сервера"),profile.Name,30,207,337,60);
        var maps=AsaMap.All.Where(m=>list.Game.Depots.Any(d=>d.Id==m.Depot)||m.Depot==AsaInstall.Base||m.Depot==profile.Map).ToArray();
        var map=c.SelectOne(L.S("Карта"),maps.Select(m=>m.Title).ToArray(),Array.FindIndex(maps,p=>p.Depot==profile.Map),384,207,256);
        var slots=c.Field(L.S("Мест"),profile.Slots.ToString(),657,207,105,3);
        var port=c.Field(L.S("Порт"),profile.Port.ToString(),779,207,127,5);
        name.Hint(L.S("По этому названию друзья найдут сервер в игре."));
        map.Hint(L.S("Выбери карту для запуска. У друзей должна быть та же карта."));
        slots.Hint(L.S("Число игроков вместе с тобой. От 1 до 250."));
        port.Hint(L.S("Обычно подходит 7777. Меняй, только если порт занят."));
        AsaProfile Read(){
            if(map.SelectedIndex<0||map.SelectedIndex>=maps.Length)throw new InvalidDataException(L.S("Выбери карту"));
            return (profile with{Name=name.Text,Map=maps[map.SelectedIndex].Depot,
                Slots=int.TryParse(slots.Text,out int n)?n:0,Port=Verified.Port(port.Text,true)}).Checked();
        }
        Action Valid(Action<AsaProfile> action)=>c.Validate(454,65,()=>action(Read()));
        void Rate(AsaProfile p){
            var draft=p.Rates?.Draft()??(preview||host==null?ServerPlan.Default:host.ReadRates());
            RateEditor(draft,0,item=>{
                var next=p with{Rates=AsaRates.From(item)};
                if(!preview)next.Save(list.Game);
                Return(next);
            },()=>Return(p),"Ascended   ·   "+AsaMap.Get(p.Map).Title);
        }
        c.ShortTile(L.S("Рейты и разведение"),L.S("Настрой опыт, сбор ресурсов, приручение и рост детёнышей."),
            "balance",30,299,430,70,Valid(Rate),display:profile.Rates==null?null:L.S("Рейты")+"  ·  "+L.S("Свои множители"));
        c.ShortTile(L.S("Моды")+"   ·   "+profile.Mods.Length,L.S("Выбери моды для этого мира. Сервер загрузит их при запуске."),
            "package",476,299,430,70,Valid(p=>AsaMods(list,p,Return,()=>Return(p),p.Mods.Length!=0)),"#8BD2FF");
        var worlds=c.ShortTile(L.S("Миры сервера"),L.S("Создать копию или вернуть мир"),"save",30,380,430,70,
            ()=>AsaSaves(list,true),"#8BD2FF");
        var connect=c.ShortTile(L.S("Как подключиться"),L.S("Скопируй команду для себя или друга в сети Radmin VPN."),
            "people",476,380,430,70,Valid(p=>AsaConnect(list,p,()=>Return(p))));
        var message=c.Panel(30,461,876,56);
        c.Action(L.S("Назад"),30,530,151,54,Back,"back",fs:17);
        var keep=c.Action(L.S("Сохранить"),196,530,217,54,Valid(p=>{
            if(!preview)p.Save(list.Game);
            Info(L.S("Готово"),L.S("Применится при следующем запуске"),()=>Return(p));
        }),"save",fs:17).Hint(L.S("Запомнить настройки в ARK Lite без запуска сервера."));
        var buttons=c.Panel(431,530,475,54);
        HostStatus? last=null;
        void Paint(HostStatus next){
            if(last==next)return;
            last=next;
            host=next.Host;
            running=next.Process;
            bool active=running!=null;
            bool unknown=next.Phase==HostPhase.Unknown;
            bool launch=host?.Ready==true&&list.Game.Ready&&!unknown&&!active;
            bool ready=next.Phase==HostPhase.Ready;
            name.IsReadOnly=port.IsReadOnly=slots.IsReadOnly=active;
            map.IsEnabled=keep.IsEnabled=!active;
            keep.Visibility=active?System.Windows.Visibility.Hidden:System.Windows.Visibility.Visible;
            worlds.IsEnabled=host!=null;
            if(host==null)worlds.Hint(L.S("Сначала установи сервер через Steam."));
            else worlds.Hint(L.S("Создать копию или вернуть мир"));
            string label=next.Phase switch{
                HostPhase.Ready=>L.S("Можно подключаться"),
                HostPhase.Starting=>L.S("Загрузка мира…"),
                HostPhase.Running=>L.S("Процесс запущен"),
                HostPhase.StoppedEarly=>L.S("Сервер остановился при запуске"),
                HostPhase.Unknown=>L.S("Проверяю состояние сервера…"),
                _=>host==null?L.S("Сервер не установлен"):!host.Ready?L.S("Нужно обновить сервер"):
                    !list.Game.Ready?L.S("Проверь состояние игры в Steam."):L.S("Можно запускать")
            };
            if(active)justSaved=false;
            if(justSaved&&launch&&next.Phase==HostPhase.Idle)label=L.S("Мир сохранён. Сервер остановлен.");
            bool good=ready||launch&&next.Phase==HostPhase.Idle;
            string detail=next.Phase switch{
                HostPhase.Ready=>L.S("Открой «Как подключиться», чтобы войти или позвать друга."),
                HostPhase.Starting=>L.S("Дождись загрузки карты и модов. Статус изменится сам."),
                HostPhase.Running=>L.S("Готовность мира пока не подтверждена. Проверь окно сервера."),
                HostPhase.StoppedEarly=>L.S("Сервер завершился при старте. Проверь журнал игры."),
                HostPhase.Unknown=>L.S("Повторю проверку автоматически."),
                _=>host==null?L.S("Сначала установи сервер через Steam."):
                   !host.Ready?L.S("Сначала закончи обновление сервера в Steam."):
                   !list.Game.Ready?L.S("Проверь состояние игры в Steam."):""
            };
            banner.Children.Clear();message.Children.Clear();buttons.Children.Clear();
            banner.Scene(9,0,0,876,109,13);
            banner.Box(0,0,876,109,"Transparent",13).Background=new System.Windows.Media.LinearGradientBrush(B("#FB102030").Color,B("#8A0D1922").Color,0);
            banner.Dot(23,48,13,good?Mint:Gold);
            banner.T(label,51,36,527,24,Text,700).Hint(detail.Length==0?L.S("Версия сервера в Steam готова к запуску."):detail);
            bool download=host==null||!host.Ready;
            var link=banner.Action(host==null?L.S("Установить в Steam"):host.Ready?L.S("Папка сервера"):L.S("Открыть загрузки"),
                600,28,253,53,()=>{
                    if(preview)return;
                    if(host==null)SteamFiles.Open("steam://install/2430930");
                    else if(host.Ready)Reveal(host.Root);
                    else SteamFiles.Open("steam://open/downloads");
                },download?"external":"folder",download,fs:17);
            link.Hint(download?"ARK: Survival Ascended Dedicated Server":
                (preview?"ARK: Survival Ascended Dedicated Server":host!.Root));
            if(detail.Length!=0)message.T(detail,0,6,876,17,
                next.Phase==HostPhase.StoppedEarly?Gold:Sub,500,height:49,wrap:true);
            connect.Background=B(ready?Deep:Card);connect.BorderBrush=B(ready?Mint:Line);
            if(running is {} local&&host is {} currentHost){
                buttons.Action(L.S("Остановить сервер"),181,0,294,54,()=>AsaStop(list,currentHost,local),
                    "stop",false,false,Danger,17).Hint(L.S("Показать варианты безопасной остановки сервера."));
            }else{
                var start=buttons.Action(L.S("Запустить сервер"),68,0,407,54,Valid(p=>{
                    if(launch&&host!=null)AsaConfirmHost(list,host,p);
                }),"play",launch,fs:18);
                start.IsEnabled=launch;
                start.Hint(launch?L.S("Проверь карту и задай пароль на следующем шаге."):detail);
            }
        }
        var phase=running==null?HostPhase.Idle:
            mockRunning||running==readyAsa?HostPhase.Ready:HostPhase.Starting;
        Paint(new(host,running,preview&&phaseExample!=null?phaseExample.Value:phase));
        WatchHost(c,host,profile.Port,Paint);
    }
    void AsaConfirmHost(AsaList list,AsaServer host,AsaProfile p)
    {
        void Back()=>AsaHostView(list,host,p);
        if(!preview)host.Preflight(list.Game,p,true);
        bool has=!preview&&GameSettings.JoinConfigured(host.Root);
        var previous=preview?null:AsaSaveSession.Load(host);
        var ini=preview?null:new IniDoc(GameSettings.UserFile(host.Root,true));
        bool enabled=preview?exampleAutoSave:previous is {AutoSave:true}&&AsaSaveSession.Enabled(ini!)&&previous.ConsolePort==AsaSaveSession.Port(ini!);
        bool reset=preview?exampleReset:AsaSaveSession.NeedsNewPassword(ini!);
        bool manual=ini!=null&&AsaSaveSession.Enabled(ini)&&previous is not {Managed:true};
        var c=Dialog(L.S("Запустить сервер?"),802,645,Back);
        c.T(AsaMap.Get(p.Map).Title+"    ·    "+p.Name,31,73,739,20,Mint,650);
        c.T(L.S("Порт")+"   "+p.Port+"      ·      "+L.S("Мест")+"   "+p.Slots+"      ·      "+L.S("Моды")+"   "+p.Mods.Length,31,108,739,17,Text)
            .Hint(L.S("Перед запуском проверим резервную копию мира. Сервер сам загрузит моды."));
        var secret=c.Secret(L.S("Пароль для входа на сервер"),30,154,741).Hint(L.S("Укажи от 8 до 64 латинских букв, цифр или знаков ! @ # $ % _ + . ~ -"));
        secret.MaxLength=64;
        c.Para(has?L.S("Оставь поле пустым, чтобы сохранить прежний пароль."):L.S("Сервер может быть виден другим игрокам. Без пароля любой, кто его найдёт, сможет войти."),31,239,737,70,17,has?Sub:Gold);
        var toggle=c.Hit(L.S("Сохранять при остановке"),30,316,741,60,()=>{},Wash,Line)
            .Hint(L.S("Лаунчер попросит сервер сохранить мир и проверит файл перед выходом. Выбор запомнится после запуска."));
        var help=c.Panel(31,387,739,103);
        void Paint(){
            var f=toggle.Face();f.Children.Clear();help.Children.Clear();
            f.Icon("save",18,17,25,enabled?Mint:Sub);
            f.T(L.S("Сохранять при остановке"),57,15,598,19,Text,650);
            f.Toggle(674,19,enabled);
            System.Windows.Automation.AutomationProperties.SetItemStatus(toggle,enabled?L.S("Вкл."):L.S("Выкл."));
            var note=enabled
                ?(reset?L.S("Для автосохранения нужен отдельный пароль администратора. Спросим перед заменой. RCON может быть доступен по сети."):
                        L.S("Включится RCON. Лаунчер использует пароль администратора сервера или создаст его. Не открывай порт RCON в интернет."))
                :manual?L.S("Твой RCON останется включён. При остановке введи пароль администратора вручную."):
                        L.S("Перед остановкой сохраняй мир в игре. Если включишь эту опцию, лаунчер сделает это сам.");
            help.Para(note,0,0,739,100,17,enabled&&reset?Gold:Sub);
        }
        toggle.Click+=(_,_)=>{enabled=!enabled;Paint();};Paint();
        c.Para(L.S("Пароли хранятся открытым текстом в GameUserSettings.ini сервера. В профиль ARK Lite они не записываются."),31,491,739,68,16);
        c.Action(L.S("Назад"),30,566,208,52,Back,"back",fs:17);
        c.Action(L.S("Запустить сервер"),267,566,505,52,()=>{
            if(preview)return;
            string value=secret.Password;secret.Clear();
            bool selected=enabled;
            void Launch(){
                WorkTask(job=>{
                    host.Preflight(list.Game,p,selected);
                    AsaWorlds.BeforeLaunch(host.Lib,job);
                    job.Token.ThrowIfCancellationRequested();
                    p.Save(list.Game);
                    AsaSaveSession? session=null;
                    var process=host.Launch(list.Game,p,value,selected,selected&&reset,s=>session=s);
                    return Task.FromResult<Action>(()=>{
                        readyAsa=null;launchedAsa=process;saveSession=session;
                        AsaHostView(list,host,p);
                    });
                });
            }
            void CheckAdmin(){
                if(selected&&reset)Question(L.S("Заменить пароль администратора?"),
                    L.S("Текущий пароль слишком короткий или совпадает с паролем игроков. ARK Lite создаст новый в INI сервера. Другим инструментам понадобится новый пароль."),
                    L.S("Заменить и запустить"),Launch,()=>AsaConfirmHost(list,host,p));
                else Launch();
            }
            if(!has&&value.Length==0)Question(L.S("Запуск без пароля"),L.S("Сервер может быть виден другим игрокам. Без пароля любой, кто его найдёт, сможет войти."),L.S("Запуск без пароля"),CheckAdmin,()=>AsaConfirmHost(list,host,p));
            else CheckAdmin();
        },"play",true,fs:18);
    }
    AsaSaveSession? saveSession;
    void AsaAutoStop(AsaList list,AsaServer host,LocalServer running,AsaSaveSession? session)
    {
        void Back()=>AsaHost(list);
        var c=Dialog(L.S("Остановить сервер?"),744,339,Back);
        c.T(AsaMap.Get(session?.Map??AsaInstall.Base).Title,31,78,680,21,Mint,650);
        c.Para(L.S("Сохраним мир и проверим запись на диск. Если сохранение не подтвердится, команда остановки не уйдёт."),31,124,679,108,18,Text);
        c.Action(L.S("Назад"),30,256,169,53,Back,"back",fs:17);
        c.Action(L.S("Сохранить и остановить"),224,256,489,53,()=>{
            if(preview||session==null)return;
            WorkTask(async j=>{
                string key=session.Credential(host,running);
                await HostActions.Stop(running,launchedAsa,session.ConsolePort,key,j,WorldWrite.Ascended(host,session.Map));
                return ()=>{readyAsa=launchedAsa=null;saveSession=null;AsaHostView(list,host,AsaProfile.Load(list.Game),justSaved:true);};
            },false);
        },"save",true,fs:17).Hint(L.S("После сохранения все игроки отключатся."));
    }
    void AsaStop(AsaList list,AsaServer host,LocalServer running)
    {
        void Back()=>AsaHost(list);
        var session=preview?null:saveSession?.Matches(host,running)==true?saveSession:AsaSaveSession.Load(host);
        if(session!=null&&!session.Matches(host,running))session=null;
        if(preview?exampleAutoSave:session is {AutoSave:true}){AsaAutoStop(list,host,running,session);return;}
        bool console=preview?exampleRcon:GameSettings.RconOn(host.Root);
        bool owned=preview||running==launchedAsa;
        if(!owned&&!console){
            Info(L.S("Остановить сервер?"),L.S("Для сервера, открытого вне ARK Lite, используй RCON или его собственное окно."),Back);
            return;
        }
        var c=Dialog(L.S("Остановить сервер?"),726,392,Back);
        PasswordBox? password=null;
        static bool HasPassword(PasswordBox p){using var s=p.SecurePassword;return s.Length>0;}
        bool confirmed=false;
        Button? stop=null;
        if(console){
            c.Para(L.S("Сначала отправим команду сохранения мира, затем попросим сервер завершить работу."),31,80,660,76,17);
            password=c.Secret(L.S("Пароль локальной консоли RCON"),30,173,666)
                .Hint(L.S("Пароль администратора этого сервера. ARK Lite не запоминает его."));
            password.PasswordChanged+=(_,_)=>{if(stop!=null)stop.IsEnabled=HasPassword(password);};
        }else{
            c.Para(L.S("Сначала сохрани мир в игре. Без RCON лаунчер может закрыть сервер, но не может сохранить последние изменения."),31,80,664,100,18,Gold);
            var ack=c.Hit(L.S("Я сохранил мир"),30,196,666,64,()=>{},Wash,Line);
            ack.Hint(L.S("Подтверди сохранение, чтобы открыть кнопку остановки."));
            void PaintAck(){
                var f=ack.Face();f.Children.Clear();f.Mark(18,22,confirmed);
                f.T(L.S("Я сохранил мир"),54,17,590,18,Text,600);
                System.Windows.Automation.AutomationProperties.SetItemStatus(ack,confirmed?L.S("Вкл."):L.S("Выкл."));
                if(stop!=null)stop.IsEnabled=confirmed;
            }
            ack.Click+=(_,_)=>{confirmed=!confirmed;PaintAck();};
            PaintAck();
        }
        c.Action(L.S("Назад"),30,305,169,55,Back,"back",fs:17);
        stop=c.Action(console?L.S("Сохранить и остановить"):L.S("Остановить сервер"),225,305,471,55,()=>{
            if(preview)return;
            string pass=password?.Password??"";
            password?.Clear();
            if(console?string.IsNullOrWhiteSpace(pass):!confirmed)return;
            int port=27020;
            if(console){
                if(!GameSettings.RconOn(host.Root))throw new IOException(L.S("RCON отключён в настройках сервера."));
                string? raw=new IniDoc(GameSettings.UserFile(host.Root,true)).Get(GameSettings.ServerSection,"RCONPort");
                if(raw!=null)port=Verified.Port(raw);
            }
            WorkTask(async j=>{
                if(host.Running()!=running)throw new IOException(L.S("Сервер уже сменился. Обнови статус."));
                string? path=console?WorldWrite.Ascended(host,session?.Map??AsaProfile.Load(list.Game).Map):null;
                await HostActions.Stop(running,launchedAsa,port,pass,j,path);
                return ()=>{readyAsa=launchedAsa=null;saveSession=null;AsaHostView(list,host,AsaProfile.Load(list.Game),justSaved:console);};
            },false);
        },"stop",console,false,console?null:Danger,17);
        stop.IsEnabled=false;
        stop.Hint(console?L.S("Пароль администратора этого сервера. ARK Lite не запоминает его."):
            L.S("Сначала сохрани мир в игре. Без RCON лаунчер может закрыть сервер, но не может сохранить последние изменения."));
    }
    void AsaConnect(AsaList list,AsaProfile p,Action back)
    {
        var remote=preview?(demoNoVpn?null:"26.12.34.56"):RadminStatus.Read().Unique;
        var c=Dialog(L.S("Как подключиться")+"   ·   Ascended",806,544,back);
        c.T(p.Name,31,79,738,23,Mint,650).Hint(L.S("Запусти игру через Steam. В меню Join Game выбери Unofficial, включи показ серверов игроков и найди сервер по названию."));
        c.Para(L.S("Скопируй свою команду и вставь её в консоль игры."),31,122,746,58,17);
        void Row(string label,string addr,int y,string hint){
            var card=c.Sheet(30,y,746,97);
            string text="open "+addr+":"+p.Port;
            card.T(label,19,12,475,16,Sub,600);
            card.T(text,19,44,496,21,Text,650).Hint(hint);
            Button? copy=null;
            copy=card.Action(L.S("Скопировать"),524,20,202,55,()=>NotifyCopy(text,copy!),"copy",fs:17).Hint(hint);
        }
        Row(L.S("На этом ПК"),"127.0.0.1",186,L.S("Используй эту команду на компьютере, где работает сервер."));
        if(remote!=null)Row(L.S("Для друга")+"   ·   Radmin VPN",remote,296,L.S("Отправь другу эту команду, когда вы будете в одной сети Radmin VPN."));
        else{
            var info=c.Sheet(30,296,746,97);
            info.Icon("people",19,35,26,Mint);
            info.Para(L.S("Для прямого подключения через Radmin VPN войдите с другом в одну сеть и обнови этот экран."),63,18,605,66,16);
            info.Tool(L.S("Обновить"),"refresh",682,24,47,48,()=>AsaConnect(list,p,back));
        }
        c.Action(L.S("Назад"),30,457,153,55,back,"back",fs:17);
        c.Action("Radmin VPN",197,457,247,55,()=>{
            if(!preview)Process.Start(new ProcessStartInfo(RadminStatus.Download(L.Code)){UseShellExecute=true})?.Dispose();
        },"external",fs:17).Hint(L.S("Скачать Radmin VPN"));
        c.Action(L.S("Играть"),465,457,311,55,()=>AsaPlay(list),"play",true,fs:18);
    }
}
