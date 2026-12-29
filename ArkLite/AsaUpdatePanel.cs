using System.Windows.Controls;
using ArkLite.Delta;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed record PatchQuote(uint From,uint To,long Network,long Reused,long Required)
{
    internal static PatchQuote For(PatchSet set)=>new(set.Before.Build,set.After.Build,set.Network,set.Reuse,set.Recommended);
}
internal sealed partial class Launcher
{
    static string AsaVersionChange(uint before,uint after)=>before+(before==after?"    ·    "+L.S("Обновление карт"):"    →    "+after);
    void AsaUpdates(AsaList list,uint? latestBuild=null,bool available=false)
    {
        var game=list.Game;
        void Back()=>AsaHome(list);
        if(AsaFor(game)&&IsActive)MarkAsaSeen();
        if(AsaNew(game)){latestBuild=asaReport.Target!.Build;available=true;}
        else if(AsaFor(game)&&asaReport.Phase==AsaPhase.Current)latestBuild??=game.Build;
        if(!game.CanPlan||!preview&&game.Lib.IsTransferring){
            var working=Dialog(L.S("Загрузки Steam")+"   ·   Ascended",770,360,Back);
            working.Action(L.S("Автообновление"),443,17,247,43,()=>AsaOptions(()=>AsaUpdates(list)),"refresh",false,true,Mint);
            working.T(L.S("Сначала заверши загрузку в Steam"),31,82,709,21,Gold,600);
            working.Para(L.S("Лаунчер не меняет файлы незавершённой установки. Для следующего патча открой «Обновления» в ARK Lite до начала загрузки в Steam."),31,139,704,112,16);
            working.Action(L.S("Назад"),30,280,139,50,Back,"back");
            working.Action(L.S("Хватит ли места?"),183,280,259,50,()=>UpdateForAsa(list),"disk");
            working.Action(L.S("Открыть загрузки"),456,280,284,50,()=>{if(!preview)SteamFiles.Open("steam://open/downloads");},"external",true);
            return;
        }
        void Render()=>AsaUpdates(list,latestBuild,available);
        var c=Dialog(L.S("Обновления")+"   ·   Ascended",868,628,Back);
        asaPassive=()=>AsaUpdates(list);
        c.Action(L.S("Автообновление"),517,17,272,43,()=>AsaOptions(()=>AsaUpdates(list)),"refresh",false,true,Mint);
        var banner=c.Sheet(30,76,808,132);
        banner.Icon(latestBuild==null?"refresh":available?"download":"check",22,23,29,Mint);
        banner.T(latestBuild==null?L.S("Проверить обновления"):available?L.S("Доступна новая версия"):L.S("Установлена последняя версия"),65,19,461,21,Text,650);
        banner.T("Steam    ·    "+(available?AsaVersionChange(game.Build,latestBuild!.Value):game.Build.ToString()),65,57,475,16,Mint,550);
        banner.T(L.S("Для проверки версии вход не нужен."),65,90,467,14,Sub);
        banner.Action(L.S("Проверить"),563,40,224,52,()=>CheckAsaUpdate(list),"refresh",!available);
        if(available&&AsaNew(game)&&asaChoice is {Mode:AsaMode.Automatic,Paused:false} cfg&&
           asaReport.Phase is AsaPhase.Ready or AsaPhase.CloseSteam){
            var target=asaReport.Target!;
            c.Tile(AsaModeLabel(cfg.Mode),AsaStatus(asaReport),"download",30,223,808,100,()=>{
                if(asaReport.Phase==AsaPhase.Ready)StartAsaPatch(cfg,target);
                else AsaOptions(Render);
            });
        }else if(available){
            c.Tile(L.S("Экономное обновление")+"   ·   β",L.S("Сначала рассчитать объём. Для получения файлов нужен QR-код Steam."),"disk",
                30,223,808,100,()=>AsaPatchIntro(list,latestBuild!.Value,Render));
        }else{
            var note=c.Sheet(30,223,808,100);
            note.Icon("disk",20,34,29,"#8BD2FF");
            note.Para(AsaFor(game)?AsaModeLabel(asaChoice!.Mode)+"    ·    "+AsaStatus(asaReport):
                L.S("Перед установкой можно рассчитать место и обновить игру по частям. Для фоновой проверки выбери «Автообновление»."),67,19,719,72);
        }
        bool history=game.Ready&&list.Report.Changed>0;
        c.T(game.Ready?L.S("Последний сеанс обновления"):L.S("Загрузки Steam"),31,349,history?527:766,17,Text,600);
        string Size(long bytes)=>bytes>0?Catalog.SimpleSize(bytes):"—";
        c.T(L.F($"Загрузка {Size(game.Download)}   ·   Обработка {Size(game.Stage)}"),31,386,history?528:796,18,Mint,600);
        if(history)c.Action(L.S("Расчёт по прошлому патчу"),563,349,275,52,()=>AsaLastPatch(list,Render),"disk");
        c.Para(L.S("Steam может собирать новые файлы рядом со старыми. Объём обработки не показывает, сколько места нужно освободить."),31,429,786,74,15);
        c.Action(L.S("Назад"),30,547,162,50,Back,"back");
        c.Action(L.S("Хватит ли места?"),205,547,259,50,()=>UpdateForAsa(list),"disk");
        if(game.Ready)c.Action(L.S("Проверить файлы"),478,547,360,50,()=>AsaCheckFiles(list,Render),"check");
        else c.Action(L.S("Открыть загрузки"),478,547,360,50,()=>{if(!preview)SteamFiles.Open("steam://open/downloads");},"external");
    }
    void AsaLastPatch(AsaList list,Action back)
    {
        if(preview){AsaEstimateView(new(4618750768,313501578213,9190775215,319275795723,45),back);return;}
        ReadPanel(job=>{
            job.Report(new(L.S("Расчёт по прошлому патчу"),L.S("Сравниваю обновления Steam")),true);
            var estimate=AsaAudit.Estimate(list.Report,SteamFiles.Root()??throw new IOException(),job.Token);
            return Task.FromResult<Action>(()=>AsaEstimateView(estimate,back));
        },false);
    }
    void AsaEstimateView(AsaEstimate estimate,Action back)
    {
        var c=Dialog(L.S("Расчёт по прошлому патчу"),906,546,back);
        c.T(L.F($"Изменилось файлов — {estimate.Count}   ·   Объём — {Catalog.SimpleSize(estimate.Changed)}"),31,81,844,18,Text,600);
        var cards=c.Sheet(30,136,846,108);
        AsaMetric(cards,19,253,L.S("Скачать из Steam"),Catalog.SimpleSize(estimate.Network),Text);
        AsaMetric(cards,295,252,L.S("Взять из игры"),Catalog.SimpleSize(estimate.Reuse),Text);
        AsaMetric(cards,570,261,L.S("Нужно с запасом"),DiskRoom.Missing(estimate.Free),Mint);
        c.Para(L.S("Так могло бы пройти прошлое обновление через ARK Lite. Расчёт использует два списка файлов из Steam и предполагает, что исходные пакеты занимали полный размер."),31,271,839,86,16);
        c.Para(L.S("Следующий патч может потребовать больше места. Точный состав станет известен после его выхода."),31,373,842,66,15,Gold);
        c.Action(L.S("Назад"),30,466,210,50,back,"back");
    }
    void AsaCheckFiles(AsaList list,Action back)
    {
        var game=list.Game;
        var c=Dialog(L.S("Проверка файлов")+"   ·   Ascended",746,425,back);
        c.T(Catalog.SimpleSize(game.Size)+"   ·   Steam "+game.Build,30,83,680,20,Mint,650);
        c.Para(list.Select(AsaAction.Space).Length>0?
            L.S("Лаунчер сверит файлы со списками Steam и оценит пустые участки в больших пакетах. Сохранения и моды пропустит. Ничего не скачает и не изменит."):
            L.S("Лаунчер прочитает все файлы игры и сверит их со списками Steam. Сохранения и моды пропустит. Ничего не скачает и не изменит."),31,143,677,103,16);
        c.Para(L.S("Для проверки закрой игру и сервер. Дождись окончания загрузок Steam."),31,255,678,61,15,Gold);
        c.Action(L.S("Назад"),30,345,208,50,back,"back");
        c.Action(L.S("Проверить файлы"),273,345,443,50,()=>{
            if(preview)return;
            WorkTask(job=>{
                var plan=PatchIndex.Installed(SteamFiles.Root()??throw new IOException(),game,job.Token);
                var check=AsaAudit.Check(game,plan,job,list.Select(AsaAction.Space),quiet);
                return Task.FromResult<Action>(()=>AsaCheckResult(check,back));
            });
        },"check",true);
    }
    void AsaCheckResult(AsaAuditResult check,Action back)
    {
        if(check.Failed.Length==0){
            string summary=L.F($"Все файлы совпали со списками Steam. Проверено файлов — {check.Checked}, объём — {Catalog.SimpleSize(check.Bytes)}.");
            if(check.EmptyBytes is long amount)summary+="\n\n"+(amount==0?
                L.S("В больших пакетах нет пустых участков для сжатия."):
                L.F($"В больших пакетах около {Catalog.SimpleSize(amount)} пустых участков. Столько места можно попробовать освободить в разделе «Сжатие и восстановление»."));
            Info(L.S("Проверка файлов"),summary,back);
            return;
        }
        var c=Dialog(L.S("Проверка файлов"),756,475,back);
        c.T(L.F($"Не удалось подтвердить файлов — {check.Failed.Length}"),31,82,687,20,Gold,650);
        c.Para(string.Join(Environment.NewLine,check.Failed.Take(3).Select(f=>Path.GetFileName(f))),31,136,692,111,16);
        c.Para(L.S("В Steam открой свойства игры, выбери «Установленные файлы» и проверь их целостность. До этого экономное обновление лучше отложить."),31,261,688,106,16);
        c.Action(L.S("Назад"),30,395,196,50,back,"back");
        c.Action(L.S("Открыть в Steam"),262,395,464,50,()=>{if(!preview)OpenSteamAsa();},"external",true);
    }
    void CheckAsaUpdate(AsaList list,bool play=false)
    {
        if(preview){AsaUpdates(list,list.Game.Build+1,true);return;}
        StopAsaProbe();
        WorkTask(async job=>{
            var game=list.Game;
            var sel=AsaCatalog.Pick(game.Depots.Select(x=>x.Id));sel.Validate();
            using var stop=CancellationTokenSource.CreateLinkedTokenSource(job.Token);
            stop.CancelAfter(TimeSpan.FromSeconds(100));
            try{
                job.Report(new(L.S("Проверить обновления"),L.S("Сверяю выбранную версию со Steam…")),true);
                await using var session=new SteamSession(true);
                await session.PublicInfoAsync(stop.Token);
                var info=await session.ReleaseAsync(sel,stop.Token);
                if(AsaInstall.Read(game.Lib)?.Mark!=game.Mark||PatchLedger.Pending(game.Lib))return OpenAsa;
                bool fresh=PatchIndex.Available(info,game);
                if(!fresh&&!PatchIndex.Matches(info,game))
                    return ()=>Info("Steam",L.S("Состав пакетов Steam изменился."),()=>AsaUpdates(list));
                return ()=>{
                    if(AsaFor(game)&&asaChoice is {Paused:false} cfg){
                        if(fresh&&cfg.Mode==AsaMode.Automatic){
                            // Use the guarded probe before any unattended download.
                            ReportAsa(new(AsaPhase.Available,info),false);asaSchedule.Reset();
                            PulseAsa(null,EventArgs.Empty);
                        }else ReportAsa(fresh?new(AsaPhase.Available,info):new(AsaPhase.Current),false);
                    }
                    if(play&&!fresh&&game.PlanLaunch().Step==AsaPlayStep.Play){
                        SteamFiles.Open("steam://run/2399830");return;
                    }
                    AsaUpdates(list,info.Build,fresh);
                };
            }catch(OperationCanceledException)when(!job.Token.IsCancellationRequested){throw new TimeoutException();}
        },false);
    }
    void AsaPatchIntro(AsaList list,uint target,Action back)
    {
        var c=Dialog(L.S("Экономное обновление")+"   ·   β",758,524,back);
        c.T("Ascended    ·    "+AsaVersionChange(list.Game.Build,target),30,74,695,18,Mint,600);
        c.Para(L.S("Выйди из Steam на ПК до начала загрузки. Закрой игру и сервер. Если Steam уже начал скачивание, закончи его в Steam."),31,131,690,89,16);
        c.Para(L.S("Подтверди вход через Steam Guard. Лаунчер запросит списки файлов и покажет, сколько нужно места. Пароль вводить не нужно."),31,239,690,90,16);
        c.Para(L.S("Файлы игры изменятся только после отдельного подтверждения. До этого момента можно выйти."),31,347,690,77,15,Gold);
        c.Action(L.S("Назад"),30,443,240,51,back,"back");
        c.Action(L.S("Рассчитать с QR-кодом"),285,443,443,51,()=>{
            if(preview)return;
            RunAsaPatch(list.Game.Lib,target);
        },"qr",true);
    }
    void AsaPatchQuote(PatchQuote quote,long free,Action<bool> decide)
    {
        var c=Dialog(L.S("Экономное обновление")+"   ·   β",906,588,()=>decide(false));
        var enough=free>=quote.Required;
        c.T("Ascended    ·    "+AsaVersionChange(quote.From,quote.To),31,72,820,17,Mint,600);
        var cards=c.Sheet(30,117,846,105);
        AsaMetric(cards,19,253,L.S("Скачать из Steam"),Catalog.SimpleSize(quote.Network),Text);
        AsaMetric(cards,295,252,L.S("Взять из игры"),Catalog.SimpleSize(quote.Reused),Text);
        AsaMetric(cards,570,261,L.S("Нужно с запасом"),DiskRoom.Missing(quote.Required),enough?Mint:Gold);
        c.T(enough?L.S("Свободно на диске")+"   ·   "+Catalog.SimpleSize(free):
            L.F($"Нужно освободить ещё {DiskRoom.Missing(quote.Required-free)}"),31,248,826,18,enough?Mint:Gold,600);
        c.Para(L.S("Лаунчер обновит большие пакеты по частям, проверит все файлы и только затем запишет новую версию в библиотеку Steam. Сохранения останутся на месте."),31,299,832,90,16);
        c.Para(L.S("Пока идёт обновление, не запускай Steam или игру. После остановки вернись в ARK Lite, чтобы продолжить или отменить изменения. Сам Steam может запросить дополнительное место."),31,398,831,90,15,Gold);
        c.Action(L.S("Назад"),30,508,222,50,()=>decide(false),"back");
        var start=c.Action(L.S("Обновить игру"),491,508,385,50,()=>decide(true),"download",true);
        start.IsEnabled=enough;start.Opacity=enough?1:.45;
    }
    async Task<bool> AskAsaPatch(Job job,PatchQuote quote,long free)
    {
        var answer=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stop=job.Token.Register(()=>answer.TrySetCanceled(job.Token));
        await Dispatcher.InvokeAsync(()=>{
            if(current!=job||job.Token.IsCancellationRequested){answer.TrySetResult(false);return;}
            AsaPatchQuote(quote,free,ok=>{
                if(answer.TrySetResult(ok)&&current==job)ProgressView();
            });
        });
        return await answer.Task;
    }
    void RunAsaPatch(Library lib,uint requested=0,bool resume=false,bool back=false)
    {
        if(preview||Busy())return;
        StopAsaProbe();
        var armed=asaChoice is {Mode:AsaMode.Automatic,Paused:false} config&&
            string.Equals(config.Root,lib.Root,StringComparison.OrdinalIgnoreCase)?config:null;
        void Guard()=>PatchCommit.Quiet(lib);
        RunOperation(async job=>{
            var ct=job.Token;
            void Status(string note)=>job.Report(new(L.S("Экономное обновление"),note),true);
            Guard();
            if(!lib.IsAsa||PatchLedger.Pending(lib)!=resume)throw PatchLedger.Damaged();
            var hold=armed!=null?AsaVault.Default.Change(armed,pause:true):null;
            using var pending=resume?PatchLedger.Open(lib):null;
            if(pending!=null){
                var previous=new PatchTransaction(pending,job,Guard);
                bool reverted=pending.Position.Phase==PatchPhase.Reverted;
                if(previous.FinalizeReceipts())return reverted?
                    ()=>Info(L.S("Готово"),L.S("Прежняя версия восстановлена. Можно открыть Steam."),OpenAsa):
                    ()=>{RegisteredPatch();Info(L.S("Игра обновлена"),L.S("Файлы проверены. Открой Steam и дождись его проверки перед игрой."),OpenAsa);};
                if(back||pending.Position.Phase is PatchPhase.Returning or PatchPhase.Reversing){
                    previous.Undo();
                    return ()=>Info(L.S("Готово"),L.S("Прежняя версия восстановлена. Можно открыть Steam."),OpenAsa);
                }
            }
            var run=AsaPatchRun.Inspect(lib,requested,pending,SteamFiles.Root()??throw PatchCommit.Busy(),Guard,ct);
            await using var session=await SteamSession.OpenAsync(
                code=>Dispatcher.InvokeAsync(()=>{if(current==job)QR(code);}),Status,ct);
            if(!await run.Execute(AsaPatchSource.From(session),job,Guard,Status,
                (quote,free)=>AskAsaPatch(job,quote,free),Safety.For(quiet).DownloadWorkers))return OpenAsa;
            if(hold!=null&&AsaVault.Default.Load()==hold)AsaVault.Default.Change(hold,pause:false);
            return ()=>{RegisteredPatch();Info(L.S("Игра обновлена"),L.S("Файлы проверены. Открой Steam и дождись его проверки перед игрой."),OpenAsa);};
        },true,true,Operation.AsaPatch);
    }
    void AsaRecovery(Library lib,RecoveryStep example=RecoveryStep.Choose)
    {
        var step=preview?example:PatchLedger.NextStep(lib);
        if(step!=RecoveryStep.Choose){
            bool check=step==RecoveryStep.CheckUpdate,ask=step==RecoveryStep.OnlyUndo;
            var page=Dialog(check?L.S("Проверка файлов"):L.S("Возврат прежней версии"),764,385);
            page.Para(check?L.S("Новая версия уже записана. Осталось сверить файлы и завершить обновление."):
                ask?L.S("Steam изменил расписание. Чтобы сохранить эти настройки, верни прежние файлы и начни обновление заново."):
                L.S("Возврат уже начался. Продолжи его без интернета, чтобы снова можно было запускать игру."),31,83,696,91,17);
            page.Para(L.S("До завершения не открывай игру и Steam. Выйди из клиента на ПК, если он уже запущен."),31,190,696,90,16,Gold);
            void Go()=>RunAsaPatch(lib,resume:true,back:!check);
            page.Action(check?L.S("Проверить файлы"):ask?L.S("Вернуть прежнюю версию"):L.S("Продолжить возврат"),30,300,704,52,()=>{
                if(ask)Question(L.S("Возврат прежней версии"),L.S("Отменить незавершённое обновление и вернуть файлы игры?"),
                    L.S("Вернуть прежнюю версию"),Go,()=>AsaRecovery(lib,example));
                else Go();
            },check?"check":"undo",true);
            return;
        }
        var c=Dialog(L.S("Обновление Ascended прервано"),764,458);
        c.Para(L.S("До завершения не открывай игру и Steam. Выйди из клиента на ПК, если он уже запущен."),31,87,696,79,17,Gold);
        c.Para(L.S("Продолжение загрузки может потребовать новый QR-код. Вернуть прежние файлы можно без интернета. Уже подтверждённую версию лаунчер только проверит и завершит очистку."),31,189,696,141,16);
        c.Action(L.S("Вернуть прежнюю версию"),30,375,324,52,()=>Question(L.S("Возврат прежней версии"),
            L.S("Отменить незавершённое обновление и вернуть файлы игры?"),L.S("Вернуть прежнюю версию"),
            ()=>RunAsaPatch(lib,resume:true,back:true),()=>AsaRecovery(lib)),"undo");
        c.Action(L.S("Продолжить"),371,375,363,52,()=>RunAsaPatch(lib,resume:true),"arrow",true);
    }
}
