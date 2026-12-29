using System.Windows;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed partial class Launcher
{
    bool auto,quiet,classic;
    string autoMark="", autoRoot="";
    DateTime changedAt=DateTime.MinValue;
    internal sealed record Measurement(string Library,string Release,long Used,long JournalWrite);
    Measurement? measured;
    string? packTarget;
    SpaceGoal? savedGoal;
    PackReading? readingSpeed;
    static string Target(Installed game)=>game.Lib.Root+"|"+game.Mark;
    bool Resuming(Installed game)=>scan!=null?scan.Processed(mode)>0&&scan.Remaining(mode)>0:
        packTarget==Target(game)||!preview&&LastFor(game)==null&&File.Exists(game.Lib.Journal);
    void TrackPack(Installed game,bool restore,int floor=0,SpaceGoal? goal=null){
        savedGoal=restore?null:goal;
        interruptedFloor=restore?0:floor;
        packTarget=restore?null:Target(game);SavePreferences();
    }
    internal sealed record Settings(PackMode Mode,bool Auto,string Mark,string Root,Measurement? Last,bool Quiet=false,bool Classic=false,string? Unfinished=null,int LargeMinimum=0,SpaceGoal? Goal=null,PackReading? Speed=null)
    {
        internal bool Waiting(Installed game)=>Auto&&Root==game.Lib.Root&&Mark!=game.Mark&&Unfinished!=Target(game);
        internal Settings Claim(Installed game)=>this with{
            Mark=game.Mark,Unfinished=Target(game),LargeMinimum=0,Goal=null
        };
        internal void Save(string path)=>LocalStore.Write(path,JsonSerializer.SerializeToUtf8Bytes(this),true);
    }
    Settings CurrentSettings()=>new(mode,auto,autoMark,autoRoot,measured,quiet,classic,packTarget,interruptedFloor,savedGoal,readingSpeed);
    static long LogStamp(Library lib)=>File.Exists(lib.Journal)?File.GetLastWriteTimeUtc(lib.Journal).Ticks:0;
    void Remember(Installed state,long used){
        measured=new(state.Lib.Root,state.Mark,Math.Clamp(used,0L,state.Raw),LogStamp(state.Lib));
        SavePreferences();
    }
    long? LastFor(Installed state)=>measured!=null&&measured.Library==state.Lib.Root&&measured.Release==state.Mark&&
        measured.JournalWrite==LogStamp(state.Lib)&&measured.Used>=0&&measured.Used<=state.Raw?measured.Used:null;
    static string Preferences=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ArkLite","settings-v1.json");
    void ReadPreferences()
    {
        if(preview||!File.Exists(Preferences))return;
        try{
            if(new FileInfo(Preferences).Length>65536)return;
            var cfg=JsonSerializer.Deserialize<Settings>(File.ReadAllText(Preferences));
            if(cfg!=null&&Catalog.Modes.Contains(cfg.Mode)){
                measured=cfg.Last;packTarget=cfg.Unfinished;
                savedGoal=cfg.Goal is {Valid:true}?cfg.Goal:null;readingSpeed=cfg.Speed;
                interruptedFloor=ExpressScope.Valid(cfg.LargeMinimum)?cfg.LargeMinimum:0;quiet=cfg.Quiet;classic=cfg.Classic;
                if(!ResumeAvailable||installed!=null)mode=cfg.Mode;
                autoRoot=cfg.Root;autoMark=cfg.Mark;auto=cfg.Auto&&installed!=null&&installed.Lib.Root==autoRoot;
                if(auto)changedAt=DateTime.UtcNow;
            }
        }catch(Exception e)when(e is IOException or JsonException or UnauthorizedAccessException){}
    }
    void SavePreferences()
    {
        if(preview)return;
        try{CurrentSettings().Save(Preferences);}
        catch(Exception e)when(LocalError(e)){}
    }
    void ClaimUpdate(Installed state)
    {
        // Persist the exact revision before touching the first file. After a
        // restart the same update is offered only through the Resume button.
        var next=CurrentSettings().Claim(state);
        next.Save(Preferences);
        autoMark=next.Mark;packTarget=next.Unfinished;interruptedFloor=0;savedGoal=null;
    }
    void ToggleAuto(){ChangeAuto();Draw();}
    void ChangeAuto()
    {
        if(installed?.Complete!=true||installed.Branch==null)return;
        var next=CurrentSettings() with{Auto=!auto,Mark=installed.Mark,Root=installed.Lib.Root};
        if(!preview)next.Save(Preferences);
        auto=next.Auto;autoMark=next.Mark;autoRoot=next.Root;
    }
    void Tick(object? sender,EventArgs args)
    {
        if(preview||current!=null||modal.Visibility==Visibility.Visible)return;
        try{
            var old=(installed?.Mark,installed?.Lib);
            var oldAsa=(deskGame?.Mark,deskGame?.Lib,deskGame?.Present,deskRecover,deskError,deskTransfer);
            Refresh();
            ObserveGames();
            if((installed?.Mark,installed?.Lib)!=old){changedAt=DateTime.UtcNow;Draw();}
            else if(oldAsa!=(deskGame?.Mark,deskGame?.Lib,deskGame?.Present,deskRecover,deskError,deskTransfer)&&AsaLanding)Draw();
            ProbeCrashes();
            CheckPacking();
            if(current!=null)return;
            if(auto&&installed?.Complete==true&&CurrentSettings().Waiting(installed)&&installed.Branch!=null&&
                (DateTime.UtcNow-changedAt).TotalSeconds>=20&&!SteamFiles.GameActive()&&!installed.Lib.IsTransferring){
                var state=installed;var chosen=mode;var policy=Safety.For(quiet);
                try{ClaimUpdate(state);}
                catch(Exception e)when(LocalError(e)){
                    auto=false;Announce("ARK Evolved",Program.SafeError(e));return;
                }
                RunOperation(async job=>{
                    var check=Maintenance.Analyze(state,job,policy.Parallelism==1);
                    var result=await Maintenance.ChangeAsync(check,chosen,false,job,policy);
                    return ()=>Finished(result,false,state,fromUpdate:true);
                },kind:Operation.Compress);
            }
        }catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or FormatException){}
    }
    void Reload(){scan=null;Refresh();Draw();}
    void LaunchGame()
    {
        if(Busy()||preview)return;
        Refresh();
        if(installed?.Complete!=true||installed.Lib.IsTransferring){Info(L.S("Steam ещё не закончил"),L.S("Заверши установку и проверку файлов в Steam."));return;}
        if(SteamFiles.Running("ShooterGame")){Info(L.S("ARK уже работает"),L.S("Переключись в окно ARK."));return;}
        BeforeGame(null,()=>SteamFiles.Open("steam://run/346110"));
    }
    void OpenFolder()
    {
        if(preview||installed==null)return;
        if(Directory.Exists(installed.Lib.Game))Process.Start(new ProcessStartInfo(installed.Lib.Game){UseShellExecute=true})?.Dispose();
    }
    void Analyze(bool nextRestore=false,bool nextPack=false,long? newGoal=null)
    {
        var state=installed;
        if(state==null)return;
        RunOperation(job=>{
            var result=Maintenance.Analyze(state,job,quiet);
            return Task.FromResult<Action>(()=>{
                scan=result;Remember(state,result.Used);
                void Open(){
                    if(scan!=result||installed?.Lib!=state.Lib||installed.Mark!=state.Mark){
                        Info(L.S("Проверка ARK"),L.S("Файл изменился. Повтори анализ."));return;
                    }
                    if(nextRestore||nextPack)ConfirmMaintenance(nextRestore,newGoal);
                }
                if(folded)OperationMessage(L.S("Готово"),L.F($"Проверено файлов — {result.Files.Count:N0}. Доступно для сжатия {Catalog.Space(result.Remaining(mode))}."),nextRestore||nextPack?Open:null);
                else{Draw();Open();}
            });
        },kind:Operation.Analyze);
    }
    void ConfirmMaintenance(bool restore,long? newGoal=null)
    {
        if(Busy())return;
        var check=scan;if(check==null)return;
        if(restore&&check.Owned==0){Info(L.S("Нечего распаковывать"),L.S("Здесь нет сжатых файлов, которые относятся к журналу ARK Lite. Другие файлы оставлены без изменений."));return;}
        if(!restore&&check.Remaining(mode)==0){packTarget=null;savedGoal=null;SavePreferences();Info(L.S("Сжатие не требуется"),L.S("Для этого режима новых файлов нет. Готовые файлы и ресурсы без экономии пропущены."));return;}
        if(!restore){ShowPackOptions(check,newGoal:newGoal);return;}
        var c=Dialog(L.S("Вернуть исходный размер?"),644,401);
        c.T(check.Install.Lib.Game,29,74,589,15,Mint,600);
        c.Para(L.F($"Будет распаковано файлов — {check.Owned:N0}. Они займут ещё примерно {Catalog.GiB(check.RestoreNeed)}. Нужен дополнительный запас для работы."),30,116,584,103,16,Text);
        c.Para(L.S("Закрой игру и сервер. Дождись конца обновлений Steam. Сохранения, настройки и исполняемые файлы не обрабатываются."),30,229,582,76);
        c.Action(L.S("Назад"),29,322,178,49,Dismiss);
        c.Action(L.S("Снять сжатие"),224,322,390,49,()=>BeginPack(check,mode,true),"restore",true);
    }
    void Finished(Outcome result,bool restore,Installed state,Scan? express=null,bool fromUpdate=false)
    {
        AddEvent(false,restore?GameEvent.Restored:fromUpdate?GameEvent.AutoCompressed:GameEvent.Compressed,state.Build,Math.Abs(result.Saved));
        if(auto){autoMark=state.Mark;autoRoot=state.Lib.Root;}
        packTarget=null;interruptedFloor=0;savedGoal=null;Remember(state,result.Size);
        scan=null;if(!folded)home=true;Refresh();if(!folded)Draw();
        string detail=restore?L.S("Дополнительно занято ")+Catalog.Space(-result.Saved)+".":L.S("Освобождено ")+Catalog.Space(result.Saved)+".";
        string warning=result.Skipped>0?L.F($"\nПропущено — {result.Skipped:N0}. {result.Warning??L.S("Некоторые файлы недоступны.")}"):"";
        if(result.TargetBytes is long target){
            var total=result.Saved+result.Credited;
            OperationMessage(total>=target?L.S("Цель достигнута"):L.S("Подходящие файлы закончились"),
                L.F($"Освобождено {Catalog.SimpleSize(total)} из {Catalog.SimpleSize(target)}.")+" "+L.S("Готовые файлы останутся сжатыми.")+warning);
            return;
        }
        if(express!=null&&express.DeferredCount>0){
            OperationMessage(L.S("Экспресс завершён"),detail+" "+L.F($"В полном режиме можно обработать ещё {express.DeferredCount:N0} мелких файлов ({Catalog.Space(express.Deferred)}).")+warning);
            return;
        }
        OperationMessage(restore?L.S("Распаковка завершена"):L.S("Обработка завершена"),
            L.F($"Изменено файлов — {result.Changed:N0}. {detail}\nТеперь игра занимает около {Catalog.GiB(result.Size)}. В Steam может остаться исходное значение.{warning}"));
    }
    internal static Meter SteamMeter(Installed? state,string fallback)
    {
        if(state is {Complete:false} app){
            if(app.Expected>0 && app.Received>=0 && app.Received<app.Expected)
                return new(L.S("Steam загружает ARK"),L.S("По данным клиента Steam. Пауза и скорость загрузки настраиваются в Steam."),app.Received,app.Expected,Network:app.Received);
            if(app.ToStage>0 && app.Staged>=0 && app.Staged<app.ToStage)
                return new(L.S("Steam устанавливает ARK"),L.S("Клиент Steam записывает файлы на диск."),app.Staged,app.ToStage);
        }
        return new(L.S("Ожидаю Steam"),fallback);
    }
    void BeginWatching()
    {
        if(Busy()||preview||library==null)return;
        var cfg=Choice;cfg.Validate();var target=library;
        Refresh();
        if(installed==null){
            if(ResumeAvailable){Info(L.S("Обнаружена незаконченная загрузка"),L.S("Продолжи её в режиме «Сразу сжимать». Иначе Steam создаст ещё одну копию."));return;}
            PathRules.RequireNtfs(target.Root);
            if(OfferStreaming(target,cfg))return;
            SteamFiles.Open("steam://install/346110");
        }
        var policy=Safety.For(quiet);
        waitingSteam=true;
        RunOperation(async job=>{
            var token=job.Token;
            string? stable=null;
            int polls=0;
            while(true){
                token.ThrowIfCancellationRequested();
                Installed? active=null;
                try{active=SteamFiles.Libraries(SteamFiles.Root()).Select(Installed.Read).FirstOrDefault(s=>s!=null);}
                catch(Exception e)when(e is IOException or InvalidDataException or FormatException){}
                string msg;
                if(active==null)msg=L.S("Подтверди установку в Steam. Не закрывай ARK Lite до завершения загрузки.");
                else if(!active.Complete||active.Lib.IsTransferring)msg=L.S("Steam устанавливает ARK. Прогресс доступен в разделе «Загрузки» клиента.");
                else if(active.Lib!=target)msg=L.F($"Игра установлена на диске {active.Lib.Short}, выбран {target.Short}. Останови ожидание и открой «Моя игра».");
                else if(active.Branch!=cfg.Branch)msg=L.F($"Выбери в Steam ветку {cfg.Branch.Id()}. Сейчас активна {active.BranchId}.");
                else if(!active.Matches(cfg)){
                    var missing=cfg.Items.Where(p=>!active.Depots.ContainsKey(p.Depot)).Select(p=>p.Title).ToArray();
                    var extra=Catalog.Packs.Where(p=>active.Depots.ContainsKey(p.Depot)&&!cfg.Depots.Contains(p.Depot)).Select(p=>p.Title).ToArray();
                    msg=L.S("Проверь DLC в Steam. ")+(missing.Any()?L.S("Не хватает — ")+string.Join(", ",missing)+". ":"")+(extra.Any()?L.S("Лишние — ")+string.Join(", ",extra)+".":"");
                }else if(SteamFiles.GameActive())msg=L.S("Закрой ARK и локальный сервер, чтобы перейти к сжатию.");
                else {
                    polls=stable==active.Mark?polls+1:1;stable=active.Mark;
                    if(polls>=4){
                        SteamFiles.EnsureQuiet(active);
                        await Dispatcher.InvokeAsync(()=>{SwitchToCompression(job);TrackPack(active,false);});
                        var info=Maintenance.Analyze(active,job,policy.Parallelism==1);
                        var result=await Maintenance.ChangeAsync(info,cfg.Mode,false,job,policy);
                        return ()=>Finished(result,false,active);
                    }
                    job.Report(new(L.S("Подготовка к сжатию"),L.S("Версия и набор карт совпали. Проверяю, завершил ли Steam запись файлов.")),true);
                    await Task.Delay(4000,token);continue;
                }
                stable=null;polls=0;
                job.Report(SteamMeter(active,msg),true);
                await Task.Delay(4000,token);
            }
        },kind:Operation.Watch);
    }
    void BeginStaged()
    {
        if(Busy()||preview||library==null)return;
        var target=library;var cfg=Choice;var policy=Safety.For(quiet);
        cfg.Validate();
        try{
            var previous=TransferRecord.Existing(target);
            if(previous!=null && (previous.Branch!=cfg.Branch.Id()||previous.Mode!=cfg.Mode.Algo()||!cfg.Depots.Order().SequenceEqual(previous.Depots.Order()))){
                Info(L.S("Здесь уже начата загрузка"),L.S("Чтобы сохранить загруженные данные, продолжи с прежними параметрами. Для отдельной установки выбери другую библиотеку."),
                    ()=>{ResumeSelection(target);Draw();},L.S("Вернуть прежний выбор"));return;
            }
            SteamFiles.EnsureFresh(target);
            policy.Check(target.Root,64L<<20);
        }catch(Exception ex){Info(L.S("Подготовка к загрузке"),Program.SafeError(ex),ConfirmStaged,L.S("Вернуться"));return;}
        RunStaged(target,cfg,policy);
    }
    void RunStaged(Library target,Selection cfg,Safety policy)
    {
        if(preview||Busy())return;
        if(target.AppId!=cfg.App)throw new InvalidDataException(L.S("Состав пакетов Steam изменился."));
        RunOperation(async job=>{
            void Status(string text)=>job.Report(new(L.S("Скачивание со сжатием"),text),true);
            var ct=job.Token;
            await using var session=await SteamSession.OpenAsync(
                s=>Dispatcher.InvokeAsync(()=>{if(current==job)QR(s);}),Status,ct);
            Status(L.S("Сверяю выбранную версию со Steam…"));
            var release=await session.ReleaseAsync(cfg,ct);
            var depots=await session.PrepareAsync(release,Status,ct);
            Status(L.S("Проверяю состав и размеры пакетов…"));
            var plan=TransferPlan.BuildPlan(cfg,release,depots);
            SteamFiles.EnsureFresh(target);
            // A catalog estimate is not a reliable hard minimum. Enforce the actual
            // working space per file and recheck Steam after a disk-space hold.
            var transfer=new Transfer(target,plan,job,policy,session.ReadAsync,()=>SteamFiles.EnsureFresh(target),owner:session.Owner);
            var result=await transfer.RunAsync();
            await job.WaitAsync();
            Status(L.S("Повторно сверяю версию перед передачей в Steam…"));
            var now=await session.ReleaseAsync(cfg,ct);
            if(now.Build!=release.Build||!now.Depots.SequenceEqual(release.Depots))
                throw new IOException(L.S("Во время установки вышло обновление. Публикация приостановлена. Выбери актуальную сборку."));
            Handover.Publish(target,plan,session.Owner,result.Receipts,job,()=>SteamFiles.EnsureFresh(target,readyToRegister:true));
            if(cfg.Ascended)return ()=>{
                AddEvent(true,GameEvent.Installed,plan.Build,result.Outcome.Saved,result.Outcome.Size);
                Refresh();Draw();
                Info(L.S("Файлы готовы для Steam"),L.F($"Ascended занимает {Catalog.SimpleSize(result.Outcome.Size)}. Сэкономлено {Catalog.SimpleSize(result.Outcome.Saved)}. Открой Steam на том же аккаунте и проверь выбранные DLC. На проверку и обновления может понадобиться ещё место."),Dismiss);
            };
            return ()=>{
                AddEvent(false,GameEvent.Installed,plan.Build,result.Outcome.Saved,result.Outcome.Size);
                home=true;scan=null;Refresh();
                if(installed!=null)Remember(installed,result.Outcome.Size);
                Draw();
                Info(L.S("Файлы готовы для Steam"),L.F($"Установлено {Catalog.GiB(result.Outcome.Size)}. Экономия от сжатия — {Catalog.GiB(result.Outcome.Saved)}. Открой Steam на том же аккаунте, проверь ветку и выбранные DLC. Дождись проверки и установки общих компонентов перед игрой."),
                    Dismiss);
            };
        },kind:Operation.Staged);
    }
}
