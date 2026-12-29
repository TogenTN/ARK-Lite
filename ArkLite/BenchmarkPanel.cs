using System.Windows;
using System.Windows.Controls;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed partial class Launcher
{
    LoadShortcut? shortcut;
    void EndShortcut(){shortcut?.Dispose();shortcut=null;}
    void BenchmarkHome()
    {
        if(installed is not {} game||!preview&&!game.Complete){NeedGame();return;}
        var pair=preview?DemoComparison:BenchPair.Load(game);
        var c=Dialog(L.S("Тест в игре"),840,685);
        c.Para(L.S("Сравни одну карту в одинаковых условиях. Первый замер сделай до сжатия, второй после. Лаунчер не меняет файлы игры во время теста."),31,70,777,76,15,Sub);
        var box=c.Sheet(30,152,780,313);
        var labels=BenchmarkCard.Labels;
        var before=BenchmarkCard.Values(pair.Before);
        var after=BenchmarkCard.Values(pair.After);
        box.T(L.S("До"),256,15,240,17,Sub,600,TextAlignment.Right);
        box.T(L.S("После"),518,15,238,17,Mint,600,TextAlignment.Right);
        if(preview)box.T(L.S("Пример данных"),20,15,227,15,Gold,600);
        if(pair.Before!=null)box.T(BenchmarkCard.Name(pair.Before),225,49,271,14,Sub,500,TextAlignment.Right).ToolTip=pair.Before.When.ToLocalTime().ToString("g");
        if(pair.After!=null)box.T(BenchmarkCard.Name(pair.After),500,49,256,14,Sub,500,TextAlignment.Right).ToolTip=pair.After.When.ToLocalTime().ToString("g");
        for(int i=0;i<4;i++){
            int y=81+i*55;
            box.Rule(21,y,738);
            box.T(labels[i],21,y+13,280,17,Text,550);
            box.T(before[i],315,y+11,181,19,Sub,600,TextAlignment.Right);
            box.T(after[i],571,y+11,185,19,Mint,600,TextAlignment.Right);
        }
        string note=pair.Both&&!pair.Match?L.S("Условия различаются или не проверены."):
            pair.Before is {Fps:null,WantedFps:true}||pair.After is {Fps:null,WantedFps:true}?
            L.S("PresentMon не получил достаточно кадров. Остальные данные сохранены."):
            L.S("Время отмечено вручную · замер в игре 30 с");
        c.Para(note,32,485,465,69,14,pair.Both&&!pair.Match?Gold:Sub);
        c.T(BenchmarkCard.Difference(pair),505,488,300,18,Mint,650,TextAlignment.Right);
        void Start(bool afterSlot){
            Action next=()=>BenchmarkSetup(game,afterSlot,Worlds.Find((afterSlot?pair.Before:pair.After)?.Map)??Worlds.All[0],false);
            if((afterSlot?pair.After:pair.Before)==null)next();
            else Question(L.S("Повторить замер?"),L.S("Успешный тест заменит прежний результат в этом столбце."),L.S("Продолжить"),next,BenchmarkHome);
        }
        c.Action(L.S("Замер до"),30,566,226,54,()=>Start(false),"fast",pair.Before==null);
        c.Action(L.S("Замер после"),269,566,230,54,()=>Start(true),"fast",pair.Before!=null&&pair.After==null);
        c.Action(L.S("Карточка PNG"),512,566,298,54,()=>ExportBenchmark(game,pair),"share",pair.Both).IsEnabled=pair.Both;
        c.T(L.S("Результаты хранятся на этом ПК. Отправка только вручную."),32,636,777,14,Sub);
    }
    void ExportBenchmark(Installed game,BenchPair pair)
    {
        var c=Dialog(L.S("Карточка PNG"),809,696,BenchmarkHome);
        c.At(new Viewbox{Child=BenchmarkCard.Create(pair,preview)},29,68,750,532);
        c.Action(L.S("Назад"),30,615,190,49,BenchmarkHome,"back");
        c.Action(L.S("Сохранить PNG"),458,615,321,49,()=>{
            if(preview)return;
            string folder=FrameMonitor.Folder(game);
            string path=Path.Combine(folder,"ARK-Lite-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff",CultureInfo.InvariantCulture)+".png");
            LocalStore.Write(path,BenchmarkCard.Png(pair),false);
            Info(L.S("Карточка сохранена"),path,()=>Reveal(folder),L.S("Открыть папку"));
        },"save",true);
    }
    void BenchmarkSetup(Installed game,bool after,World world,bool withFps)
    {
        bool installedTool=preview||FrameMonitor.Available(game);
        var c=Dialog(after?L.S("Замер после"):L.S("Замер до"),762,641,BenchmarkHome);
        c.T(L.S("Открой главное меню ARK и вернись сюда."),31,75,700,17,Sub);
        var available=Worlds.All.Where(w=>game.Depots.ContainsKey(w.Depot)).ToArray();
        if(available.Length==0)available=[Worlds.All[0]];
        var picker=c.SelectOne(L.S("Карта"),available.Select(w=>w.Label).ToArray(),Math.Max(0,Array.IndexOf(available,world)),31,131,397);
        World Selected()=>available[Math.Max(0,picker.SelectedIndex)];
        c.Action(L.S("Запустить ARK"),448,154,282,47,LaunchGame,"play");
        var fps=c.Hit(L.S("Замер FPS"),31,228,699,94,()=>{
            var map=Selected();
            if(withFps||installedTool){BenchmarkSetup(game,after,map,!withFps);return;}
            Question(L.S("Загрузить PresentMon?"),L.S("Официальная утилита Intel с GitHub, около 1 МБ. SHA-256 проверяется до запуска. Установка драйверов не требуется.")+
                "\n"+FrameMonitor.Tool(game),L.S("Загрузить и включить"),()=>{
                    WorkTask(async j=>{await FrameMonitor.Install(game,j);return ()=>BenchmarkSetup(game,after,map,true);},false);
                },()=>BenchmarkSetup(game,after,map,false));
        },Card,Line).Face();
        fps.T(L.S("Замер FPS")+"   ·   PresentMon",20,12,525,17,Text,650);
        fps.Toggle(633,15,withFps);
        fps.T(installedTool?L.S("Только процесс ARK. Если нет доступа к кадрам, FPS не появится."):
            L.S("По желанию · отдельная загрузка с GitHub, около 1 МБ."),20,50,652,14,Sub);
        c.Para(L.S("Сначала измерю папку игры. Затем вернись в ARK и дважды нажми Ctrl + Shift + F8. Один раз в начале загрузки карты и ещё раз, когда сможешь двигаться."),32,355,695,101,16,Text);
        c.Para(L.S("Ещё 30 секунд оставайся в той же сцене. Запишу пик памяти игры. При повторе используй те же настройки и моды."),32,464,689,72,15,Sub);
        c.Action(L.S("Назад"),31,554,163,54,BenchmarkHome,"back");
        c.Action(L.S("Подготовить тест"),359,554,371,54,()=>{
            var map=Selected();
            if(preview){ArmBenchmark(game,map,after,withFps,null,0);return;}
            using var process=FrameMonitor.GameProcess(game);
            if(process==null){Info(L.S("Открой ARK"),L.S("Открой главное меню ARK и вернись сюда."),()=>BenchmarkSetup(game,after,map,withFps),L.S("Назад"));return;}
            int pid=process.Id;
            WorkTask(j=>{
                var disk=SpaceReport.Read(game.Lib.Game,j,quiet);
                if(disk.Skipped>0)throw new IOException(L.S("Часть файлов недоступна. Проверь папку игры перед замером."));
                return Task.FromResult<Action>(()=>ArmBenchmark(game,map,after,withFps,disk,pid));
            });
        },"fast",true);
    }
    void ArmBenchmark(Installed game,World map,bool after,bool withFps,SpaceReport? disk,int pid)
    {
        var c=Dialog(L.S("Загрузка карты"),728,496,BenchmarkHome);
        var watch=new Stopwatch();
        c.Scene(Worlds.Index(map.Depot),31,77,665,133);
        c.Box(31,77,665,133,"#870D131B",9);
        c.T(map.Label,53,111,599,26,Text,700);
        c.T("Ctrl + Shift + F8",55,154,604,17,Mint,650);
        var hint=c.T("",32,238,659,16,Text,500,TextAlignment.Left,109,true);
        var block=c.Panel(305,404,391,54);
        void Mark(uint source){
            if(preview)return;
            if(source!=0&&source!=pid)return;
            using var active=FrameMonitor.GameProcess(game);
            if(active==null||active.Id!=pid){Info(L.S("Тест остановлен"),L.S("ARK закрылась до конца замера."),BenchmarkHome);return;}
            if(!watch.IsRunning){watch.Start();Paint();return;}
            double elapsed=watch.Elapsed.TotalSeconds;
            if(elapsed<0.5)return;
            if(elapsed>7200){Info(L.S("Тест остановлен"),L.S("Проведи замер заново."),BenchmarkHome);return;}
            EndShortcut();
            WorkTask(async job=>{
                using var gameProcess=FrameMonitor.GameProcess(game);
                if(gameProcess==null||gameProcess.Id!=pid)throw new IOException(L.S("ARK закрылась до конца замера."));
                var result=await FrameMonitor.Record(game,gameProcess,withFps,job);
                var sample=new BenchSample(map.Code,game.BranchId,game.Build,game.Version,VideoPreset.Fingerprint(game.Lib.Game),
                    BenchSample.ModSet(Workshop.Ready(game.Lib.Game)),DateTime.UtcNow,elapsed,result.Peak,disk!.OnDisk,result.Fps,withFps);
                job.Token.ThrowIfCancellationRequested();
                if(!sample.Valid)throw new InvalidDataException(L.S("Проведи замер заново."));
                BenchPair.Load(game).Put(sample,after).Save(game);
                return BenchmarkHome;
            },false);
        }
        void Paint(){
            bool running=watch.IsRunning;
            hint.Text=running?L.S("Когда сможешь двигаться, отметь конец загрузки и оставайся в игре ещё 30 секунд."):
                L.S("В начале загрузки карты нажми Ctrl + Shift + F8. Повтори, когда сможешь двигаться. Или используй кнопки здесь.");
            if(!preview&&shortcut?.Active!=true)hint.Text=L.S("Сочетание занято. Отметь начало и конец загрузки кнопками в лаунчере.");
            block.Children.Clear();
            block.Action(running?L.S("Карта открылась"):L.S("Начать отсчёт"),0,0,391,54,()=>Mark(0),"fast",true);
        }
        c.Action(L.S("Отмена"),31,404,180,54,BenchmarkHome);
        if(!preview)shortcut=new LoadShortcut(this,id=>{if(id!=0)Mark(id);});
        Paint();
    }
}
