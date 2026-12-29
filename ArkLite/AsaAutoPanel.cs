using System.Windows;
using System.Windows.Controls;
using ArkLite.Delta;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed partial class Launcher
{
    static string AsaLimit(long cap)=>cap==0?L.S("Без лимита"):Catalog.SimpleSize(cap);
    static string AsaStatus(AsaReportState report)=>report.Phase switch{
        AsaPhase.Off=>L.S("Выключено"),
        AsaPhase.Waiting=>L.S("Жду проверки версии"),
        AsaPhase.Current=>L.S("Установлена последняя версия"),
        AsaPhase.Available=>L.S("Вышел патч. Открой «Обновления», чтобы выбрать время установки."),
        AsaPhase.CloseSteam=>L.S("Вышел патч. Выйди из Steam на ПК, и ARK Lite начнёт обновление."),
        AsaPhase.Playing=>L.S("Жду закрытия игры и сервера"),
        AsaPhase.SteamTransfer=>L.S("Закончи текущую загрузку в Steam"),
        AsaPhase.Ready=>L.S("Нашёл патч. Скоро начну расчёт места."),
        AsaPhase.OverLimit=>L.F($"Для патча нужно скачать {Catalog.SimpleSize(report.Quote!.Network)}. Это больше лимита."),
        AsaPhase.Insufficient=>L.F($"Нужно освободить ещё {DiskRoom.Missing(report.Gap)}"),
        AsaPhase.Paused=>L.S("На паузе. Продолжу только по твоей команде."),
        AsaPhase.NeedsSetup=>L.S("Проверь установку и выбери режим заново"),
        AsaPhase.Recovery=>L.S("Открой Ascended и заверши восстановление перед запуском Steam."),
        AsaPhase.AuthExpired=>L.S("Сеанс истёк. Включены только уведомления."),
        AsaPhase.Applied=>L.S("Патч установлен. Открой Steam для проверки."),
        AsaPhase.Offline=>L.S("Нет связи со Steam. Повторю позже."),
        AsaPhase.Inspect=>L.S("Обновление остановлено. Проверь файлы и настройки Steam."),
        _=>L.S("Не вижу выбранную установку Ascended")
    };
    static string AsaModeLabel(AsaMode mode)=>mode switch{
        AsaMode.Alert=>L.S("Только уведомлять"),
        AsaMode.Automatic=>L.S("Обновлять автоматически"),
        _=>L.S("Выключено")
    };
    void AsaOptions(Action back)
    {
        if(Busy())return;
        MarkAsaSeen();
        var config=asaChoice;
        void Again()=>AsaOptions(back);
        if(asaInvalid){
            Question(L.S("Автообновление ASA"),AsaConsent.Unsafe().Message+"\n\n"+
                L.S("Лаунчер удалит местную копию сеанса. Настройки Steam останутся как есть."),
                L.S("Сбросить и забыть вход"),()=>AsaPreference(()=>AsaVault.Default.Clear(null,true),Again),back);
            return;
        }
        var mode=config?.Mode??AsaMode.Off;
        bool on=mode!=AsaMode.Off,full=mode==AsaMode.Automatic;
        bool restore=config is {Enabled:false,Prior:not null};
        bool repair=asaReport.Phase is AsaPhase.NeedsSetup or AsaPhase.Missing;
        bool recover=asaReport.Phase==AsaPhase.Recovery;
        var c=Dialog(L.S("Автообновление ASA")+"   ·   β",868,619,back);
        asaPassive=Again;
        var status=c.Sheet(30,75,808,109);
        status.Dot(21,24,10,asaReport.NeedsAttention||config?.Paused==true?Gold:on?Mint:Sub);
        string checkedAt=asaChecked is {} t?t.ToLocalTime().ToString("t",L.Culture):"";
        status.T(AsaModeLabel(mode)+(on&&checkedAt!=""?"    ·    "+L.F($"Проверено в {checkedAt}"):""),44,14,519,17,Text,650);
        status.Para(!on?restore?L.S("В Steam осталось обновление при запуске. Можно вернуть прежнюю настройку."):
            L.S("Выбери, кто будет устанавливать патчи Ascended. Остальные игры не изменятся."):
            asaCheck!=null?L.S("Сверяю выбранную версию со Steam…"):AsaStatus(asaReport),44,49,on||restore?521:734,55,15);
        if(recover)status.Action(L.S("Восстановление"),585,31,205,46,OpenAsa,"undo",true);
        else if(restore)status.Action(L.S("Настройка Steam"),571,31,219,46,()=>AsaRestoreChoice(config!,Again),"undo");
        else if(full&&!repair){
            bool paused=config!.Paused;
            status.Action(paused?L.S("Продолжить"):L.S("Пауза"),599,31,190,46,
                ()=>AsaPreference(()=>AsaVault.Default.Change(config,pause:!paused),Again),paused?"play":"pause",paused);
        }else if(on&&asaReport.HasUpdate)
            status.Action(L.S("К обновлению"),567,31,222,46,OpenAsaUpdates,"download",true);
        else if(on&&!repair){
            var check=status.Action(L.S("Проверить"),599,31,190,46,()=>CheckAsaNow(Again),"refresh");
            check.IsEnabled=asaCheck==null;
        }
        void Card(int y,AsaMode option,string hint){
            bool selected=mode==option;
            string title=AsaModeLabel(option);
            void Select(){
                if(recover){OpenAsa();return;}
                if(!repair&&selected){
                    if(option==AsaMode.Automatic)AsaCapEditor(config!,Again);
                    else CheckAsaNow(Again);
                }else if(mode==AsaMode.Automatic&&option==AsaMode.Alert){
                    Question(title,L.S("Перестать устанавливать патчи автоматически и забыть вход? Уведомления останутся."),
                        L.S("Забыть вход"),()=>AsaPreference(()=>AsaVault.Default.Forget(config!,true),Again),Again);
                }else AsaConfirm(option,Again);
            }
            var btn=c.Hit(title,30,y,808,95,Select,selected?Deep:Ui.Card,selected?Mint:Line);
            var pane=btn.Face();
            pane.Mark(21,36,selected,true);
            pane.T(title,62,14,669,18,Text,650);
            pane.Para(hint,62,46,686,45,15);
            pane.Icon("next",762,36,19,selected?Mint:Sub);
            System.Windows.Automation.AutomationProperties.SetHelpText(btn,hint);
            System.Windows.Automation.AutomationProperties.SetItemStatus(btn,selected?L.S("Вкл."):L.S("Выкл."));
        }
        Card(197,AsaMode.Alert,L.S("Проверка без входа. Ты решаешь, когда скачать патч, и подтверждаешь QR каждый раз."));
        Card(304,AsaMode.Automatic,full&&!repair?
            L.F($"Вход сохранён. Лимит на патч — {AsaLimit(config!.Limit)}. Нажми, чтобы изменить."):
            L.S("После твоего согласия и QR лаунчер запомнит вход и сам установит патч."));
        string note=config?.Last is {} last?L.F($"Последний патч — {AsaVersionChange(last.Before,last.After)}. Скачано по расчёту — {Catalog.SimpleSize(last.Download)}. Из игры — {Catalog.SimpleSize(last.Reused)}."):
            L.S("ARK Lite проверяет версию при открытии и каждые 30 минут, пока работает. Его можно свернуть.");
        c.Para(note,31,418,804,52,15,Sub);
        c.Para(L.S("Для установки закрой Steam, игру и сервер. При запуске игры Steam всё ещё может начать обновление."),31,475,803,56,15,Gold);
        c.Action(L.S("Назад"),30,540,169,49,back,"back");
        if(full&&asaReport.Phase is AsaPhase.OverLimit or AsaPhase.Insufficient)
            c.Action(L.S("К обновлению"),214,540,209,49,OpenAsaUpdates,"download");
        else if(full&&!repair&&!recover&&!config!.Paused)
            c.Action(L.S("Проверить"),214,540,209,49,()=>CheckAsaNow(Again),"refresh");
        if(on)c.Action(full?L.S("Выключить и забыть вход"):L.S("Выключить"),452,540,386,49,()=>{
            if(full)Question(L.S("Выключить и забыть вход"),L.S("Лаунчер удалит местную копию сеанса. Настройки Steam останутся как есть.")+"\n\n"+
                L.S("Вернуть прежнюю настройку Steam можно после отключения."),L.S("Выключить и забыть вход"),()=>AsaDisable(config!,Again),Again);
            else AsaDisable(config!,Again);
        },"close");
    }
    void CheckAsaNow(Action repaint)
    {
        if(preview||current!=null||folded||asaChoice?.Enabled!=true||asaChoice.Paused||asaCheck!=null)return;
        asaSchedule.Reset();asaReport=new(AsaPhase.Waiting);
        PulseAsa(null,EventArgs.Empty);
        repaint();
    }
    void AsaPreference(Action change,Action after)
    {
        if(preview||Busy())return;
        StopAsaProbe();
        try{change();}
        catch(Exception ex){ReadAsaChoice();Info(L.S("Автообновление ASA"),Program.SafeError(ex),after);return;}
        ReadAsaChoice();after();PulseAsa(null,EventArgs.Empty);
    }
    void AsaDisable(AsaConsent config,Action after)
    {
        AsaPreference(()=>AsaVault.Default.Forget(config,false),()=>{
            if(asaChoice is {Enabled:false,Prior:not null} off)AsaRestoreChoice(off,after);
            else after();
        });
    }
    void AsaRestoreChoice(AsaConsent disabled,Action after)
    {
        var c=Dialog(L.S("Настройка Steam"),771,419,after);
        c.T(L.S("Автообновление в ARK Lite выключено"),31,78,706,20,Mint,650);
        c.Para(L.S("Вернуть прежний режим обновлений Ascended в Steam? Для этого выйди из Steam, закрой игру и сервер."),31,133,700,95,16);
        c.Para(L.S("Если оставить обновление при запуске, Steam может скачать патч, когда ты решишь поиграть."),31,232,701,85,15,Gold);
        c.Action(L.S("Оставить как есть"),30,339,302,50,()=>AsaPreference(()=>AsaVault.Default.Clear(disabled),after),"check");
        c.Action(L.S("Вернуть настройку Steam"),345,339,396,50,()=>AsaPreference(()=>{
            var game=AsaAutomatic.Locate(disabled,SteamFiles.Libraries(SteamFiles.Root()))??throw AsaSteamPolicy.Changed();
            AsaEnrollment.Restore(game,AsaVault.Default,disabled,()=>PatchCommit.Quiet(game.Lib));
        },after),"undo",true);
    }
    static ComboBox AsaCap(Canvas c,long current,double y)
    {
        var values=AsaConsent.Caps;
        var pick=c.SelectOne(L.S("Лимит на один патч"),values.Select(AsaLimit).ToArray(),Array.IndexOf(values,current),31,y,260);
        c.Para(L.S("Если расчёт выше лимита, ARK Lite только сообщит о патче. Служебный трафик и повторы не учитываются."),312,y+4,c.Width-345,82,15);
        return pick;
    }
    void AsaCapEditor(AsaConsent config,Action after)
    {
        var c=Dialog(L.S("Лимит на один патч"),826,366,after);
        var cap=AsaCap(c,config.Limit,88);
        c.Para(L.S("После сохранения лаунчер повторит проверку, если ты не поставил обновления на паузу."),31,198,762,68,15,Gold);
        c.Action(L.S("Назад"),30,284,210,51,after,"back");
        c.Action(L.S("Сохранить"),453,284,343,51,()=>AsaPreference(
            ()=>AsaVault.Default.Change(config,limit:AsaConsent.Caps[cap.SelectedIndex]),after),"check",true);
    }
    void AsaConfirm(AsaMode mode,Action back)
    {
        bool full=mode==AsaMode.Automatic;
        int h=full?646:466;
        var c=Dialog(AsaModeLabel(mode)+"   ·   ASA",861,h,back);
        var info=c.Sheet(30,78,801,108);
        info.Icon("refresh",21,23,28,Mint);
        info.Para(L.S("Только для Ascended в Steam выберу «Обновлять при запуске». Steam сможет начать загрузку, если ты запустишь игру до установки патча."),69,17,704,85,16,Text);
        c.Para(full?L.S("Пока ARK Lite открыт, он сам скачает и установит патчи без новых запросов. Для установки нужны свободное место и закрытые Steam, игра и сервер."):
            L.S("ARK Lite проверит версию без входа. Для установки каждого патча подтверди QR в Steam Guard и проверь расчёт. Вход не сохраняется."),31,209,792,91,16);
        ComboBox? cap=null;
        if(full){
            cap=AsaCap(c,asaChoice?.Limit??0,306);
            c.Para(L.S("Разрешая вход, ты сохраняешь сеанс Steam под защитой Windows. Им сможет воспользоваться тот, у кого есть доступ к твоему профилю. Удалить его можно кнопкой «Выключить и забыть вход»."),31,404,799,101,15,Gold);
        }
        c.T(L.S("Перед включением выйди из Steam на ПК и закрой игру и сервер."),31,h-127,791,15,full?Sub:Gold,600);
        c.Action(L.S("Назад"),30,h-81,222,51,back,"back");
        c.Action(full?L.S("Разрешить сохранение и показать QR"):L.S("Включить уведомления"),295,h-81,536,51,()=>{
            if(preview||Busy())return;
            long limit=cap==null?0:AsaConsent.Caps[cap.SelectedIndex];
            var previous=asaChoice;
            StopAsaProbe();
            RunOperation(async job=>{
                var libs=SteamFiles.Libraries(SteamFiles.Root());
                var game=AsaInstall.Find(libs);
                if(game?.Present!=true)throw new IOException(L.S("Сначала установи Ascended в Steam."));
                var vault=AsaVault.Default;
                void Guard(){job.Token.ThrowIfCancellationRequested();PatchCommit.Quiet(game.Lib);}
                var intent=AsaEnrollment.Plan(game,vault,mode,limit,Guard);
                if(intent.Previous!=previous)throw AsaSteamPolicy.Changed();
                AsaGrant? grant=null;
                if(full){
                    job.Report(new(L.S("Вход через Steam Guard"),L.S("Подключаюсь к Steam…")),true);
                    grant=await SteamSession.EnrollAsync(code=>Dispatcher.InvokeAsync(()=>{if(current==job)QR(code);}),intent.Target.Owner,job.Token);
                }
                Guard();intent.Apply(vault,grant,Guard);
                return ()=>{back();PulseAsa(null,EventArgs.Empty);};
            },true,false,Operation.AsaConsent);
        },full?"qr":"check",true);
    }
}
