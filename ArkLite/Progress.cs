using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using QRCoder;
using static ArkLite.Ui;

namespace ArkLite;
internal sealed partial class Launcher
{
    TextBlock? workHeader,workDetail,workAmount,workFraction,workSaved,workSpeed,workTime,workTimeCaption,workCaption,workNote,workHint;
    Border? bar,glow;
    Canvas? pauseArea;
    bool waitingSteam,auxiliary,allowPause=true;
    Meter? latest;
    TranslateTransform? pulseMove;
    TextBlock? rateStatus;
    Canvas? quietStatus;
    void ShowRateWait(long seconds)
    {
        if(rateStatus==null||workHeader==null||folded)return;
        bool show=seconds>0&&current?.IsPaused!=true&&current?.Token.IsCancellationRequested!=true;
        rateStatus.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        if(quietStatus!=null)quietStatus.Visibility=show?Visibility.Collapsed:Visibility.Visible;
        if(show)rateStatus.Text=L.F($"Лимит скорости · ожидание {seconds} с");
    }
    // Translate on the compositor. Animating Canvas.Left rearranges the panel
    // on every frame, even when the data displayed by the panel has not changed.
    void StopPulse()
    {
        pulseMove?.BeginAnimation(TranslateTransform.XProperty,null);pulseMove=null;
        if(glow!=null)glow.Visibility=Visibility.Collapsed;
    }
    void SyncPulse()
    {
        if(glow==null)return;
        bool show=workHeader!=null&&!folded&&MotionVisible&&modal.Visibility==Visibility.Visible&&
            current is {} job&&!job.Token.IsCancellationRequested&&!job.IsPaused&&
            (latest==null||latest.Total<=0||latest.Unit==ProgressUnit.Scan);
        if(show==(pulseMove!=null))return;
        if(!show){StopPulse();return;}
        glow.RenderTransform=pulseMove=new TranslateTransform();
        var move=new DoubleAnimation(0,764,TimeSpan.FromSeconds(1.8)){RepeatBehavior=RepeatBehavior.Forever};
        Timeline.SetDesiredFrameRate(move,30);
        pulseMove.BeginAnimation(TranslateTransform.XProperty,move);
        glow.Visibility=Visibility.Visible;
    }
    void ProgressView()
    {
        StopPulse();
        var c=Dialog(TaskTitle,686,498,locked:true);
        quietStatus=null;
        if(quiet&&!auxiliary){
            quietStatus=c.Panel(408,25,204,32);
            quietStatus.Icon("leaf",0,4,19,Mint);
            quietStatus.T(L.S("Щадящий режим"),28,2,176,14,Mint,600);
        }
        rateStatus=c.T("",340,27,266,14,Mint,600,TextAlignment.Right);
        rateStatus.IsHitTestVisible=false;
        rateStatus.Visibility=Visibility.Collapsed;
        workHeader=c.T(L.S("Подготовка…"),31,83,622,23,Text,650);
        workDetail=c.T(L.S("Проверяю параметры"),31,123,624,15,Sub,400,TextAlignment.Left,67,true);
        var track=c.Panel(31,198,624,10);
        track.ClipToBounds=true;
        track.Box(0,0,624,10,"#263945",5);
        bar=track.Box(0,0,0,10,Mint,5);
        glow=track.Box(-140,0,140,10,Mint,5);
        glow.Visibility=Visibility.Collapsed;
        workAmount=c.T("",31,219,485,15,Sub);
        workFraction=c.T("",523,216,132,18,Mint,650,TextAlignment.Right);
        c.Box(31,260,624,90,"#0D1720",11,Line);
        for(int i=1;i<=2;i++)c.Box(31+i*208,279,1,51,Line,0);
        c.Icon("pulse",48,277,18,Mint);
        workCaption=c.T(L.S("Скорость"),73,275,155,14,Sub,500);
        workSpeed=c.T("—",49,300,180,19,Text,650);
        c.Icon("clock",256,277,18,Mint);
        workTimeCaption=c.T(L.S("Осталось"),282,275,151,14,Sub,500);
        workTime=c.T("—",257,300,185,19,Text,650);
        c.Icon("disk",464,277,18,Mint);
        workNote=c.T(L.S("Освобождено"),488,275,158,14,Sub,500);
        workSaved=c.T("—",465,300,182,19,Mint,650);
        var hint=waitingSteam?L.S("Остановка завершит ожидание. Steam продолжит загрузку."):
            L.S("При паузе или остановке лаунчер завершит проверку начатых файлов.");
        workHint=c.T(hint,31,363,624,14,Sub,400,TextAlignment.Left,48,true);
        pauseArea=c.Panel(30,417,334,50);PauseButton();
        if(CanFold)c.Action(L.S("В фон"),225,417,164,50,FoldJob,"minus");
        cancelButton=c.Action(StopLabel,CanFold?405:386,417,CanFold?250:269,50,StopCurrent,"close");
        ShowMeter(latest??new(L.S("Подготовка…"),L.S("Проверяю параметры")));
    }
    void PauseButton()
    {
        if(pauseArea==null)return;
        var area=pauseArea;area.Children.Clear();
        if(waitingSteam){area.Action(L.S("Показать ARK в Steam"),0,0,275,49,()=>SteamFiles.Open("steam://nav/games/details/346110"),"external");return;}
        if(auxiliary&&!allowPause){if(workHint!=null)workHint.Text=L.S("Остановка отменит ожидание. Уже выполненные действия сохранятся.");return;}
        if(workHint!=null&&!(operation==Operation.Staged&&latest?.FreeDisk!=null))
            workHint.Text=auxiliary?L.S("Обработка продолжится с текущего шага после снятия паузы."):L.S("При паузе или остановке лаунчер завершит проверку начатых файлов.");
        if(operation==Operation.AsaPatch&&workHint!=null)
            workHint.Text=L.S("При остановке прогресс сохранится. До завершения или отката не запускай Steam.");
        bool paused=current?.IsPaused==true||preview&&latest?.MissingDisk>0;
        area.Action(paused?L.S("Продолжить"):L.S("Пауза"),0,0,CanFold?179:219,49,()=>{
            current?.Pause(!paused);
            if(latest!=null)ShowMeter(latest);
            PauseButton();
        },paused?"play":"pause",paused);
    }
    void StopCurrent()
    {
        if(current==null||current.Token.IsCancellationRequested)return;
        if(!auxiliary&&operation!=Operation.Analyze&&auto){auto=false;SavePreferences();}
        if(cancelButton!=null)cancelButton.IsEnabled=false;
        pauseArea?.Children.Clear();
        current.Cancel();
        ShowRateWait(0);StopPulse();
        if(workHeader!=null)workHeader.Text=L.S("Останавливаю операцию…");
    }
    void ShowMeter(Meter m)
    {
        latest=m;
        if(folded)UpdateChip();
        if(current?.Token.IsCancellationRequested==true)return;
        bool paused=current?.IsPaused==true||preview&&m.MissingDisk>0;
        bool unknown=m.Total<=0||m.Unit==ProgressUnit.Scan;
        if(workHeader==null&&!folded)return;
        if(!folded){
        ShowRateWait(current?.RateWait??0);
        bool low=m.MissingDisk>0&&paused;
        workHeader!.Text=low?L.S("Пауза · мало места"):paused?L.S("Пауза"):m.Title;
        workHeader.Foreground=B(low?Gold:Text);workDetail!.Text=m.Detail;
        workDetail.ToolTip=m.Detail;
        bar!.Width=unknown?0:624*m.Ratio;
        SyncPulse();
        bool simpleUnits=!details||operation is Operation.Staged or Operation.AsaPatch;
        string Size(long value)=>simpleUnits?Catalog.SimpleSize(value):Catalog.Space(value);
        workAmount!.Text=unknown?"":m.Unit==ProgressUnit.Seconds?L.F($"{m.Done} / {m.Total} с"):m.Unit==ProgressUnit.Files ? L.F($"{m.Done:N0} из {m.Total:N0} файлов"):$"{Size(m.Done)}   /   {Size(m.Total)}";
        static string Percent(double value)=>(value*100).ToString("0.0",L.Culture)+"%";
        workFraction!.Text=unknown?"":Percent(m.Ratio);
        workCaption!.Text=m.Network.HasValue?L.S("Сеть Steam"):m.Unit is ProgressUnit.Files or ProgressUnit.Scan?L.S("Проверка"):L.S("Обработка");
        workSpeed!.Text=paused?L.S("Пауза"):m.Unit==ProgressUnit.Seconds?"—":
            simpleUnits&&m.Unit==ProgressUnit.Bytes&&m.Speed is >0?m.Speed<1_000_000?L.F($"{m.Speed/1000:0.#} КБ/с"):L.F($"{m.Speed/1_000_000:0.#} МБ/с"):m.SpeedLabel;
        workTime!.Text=paused?"—":m.Remaining;
        workTimeCaption!.Text=m.Unit==ProgressUnit.Scan?L.S("Прошло"):L.S("Осталось");
        bool showCount=m.Saved==0&&(m.Files>0||m.Unit==ProgressUnit.Files);
        workNote!.Text=showCount?L.S("Файлов"):m.Saved<0?L.S("Возвращено"):waitingSteam?m.Network.HasValue?L.S("Загружено"):L.S("Записано"):L.S("Освобождено");
        workSaved!.Text=showCount?(m.Unit==ProgressUnit.Files?m.Done:m.Files).ToString("N0"):
            m.Saved!=0?Size(Math.Abs(m.Saved)):waitingSteam&&!unknown?Size(m.Done):"—";
        if(m.FileVerification is double fraction){
            workCaption.Text=L.S("Текущий файл");
            workSpeed.Text=paused?L.S("Пауза"):Percent(fraction);
            workTimeCaption.Text=L.S("Прошло");
            var elapsed=TimeSpan.FromSeconds(m.Elapsed);
            workTime.Text=$"{(long)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
        }
        if(m.Unit==ProgressUnit.Scan){
            var active=TimeSpan.FromSeconds(m.Elapsed);
            workCaption.Text=L.S("Скорость");
            workTime.Text=$"{(long)active.TotalHours:00}:{active.Minutes:00}:{active.Seconds:00}";
            workNote.Text=L.S("Проверено");
            workSaved.Text=m.Done>0?Catalog.SimpleSize(m.Done):"—";
        }
        if(m.Unit==ProgressUnit.Seconds){
            workCaption.Text=L.S("Тест в игре");workSpeed.Text="ARK";
            workNote.Text=L.S("Пик памяти ARK");workSaved.Text=Catalog.SimpleSize(m.SampleRam);
        }
        if(m.Unit==ProgressUnit.Patch){
            var active=TimeSpan.FromSeconds(m.Elapsed);
            workAmount.Text=L.F($"{m.Files:N0} из {m.FileTotal:N0} файлов");
            workCaption.Text=L.S("Прошло");
            workSpeed.Text=paused?L.S("Пауза"):$"{(long)active.TotalHours:00}:{active.Minutes:00}:{active.Seconds:00}";
            workNote.Text=L.S("Свободно на диске");
            workSaved.Text=m.FreeDisk.HasValue?Catalog.SimpleSize(m.FreeDisk.Value):"—";
        }
        if(operation==Operation.Staged&&workHint!=null&&m.FreeDisk is long free){
            workHint.Text=low?L.S("Освободи место и нажми «Продолжить». Готовые файлы сохранены."):
                L.F($"Свободно на диске — {Catalog.SimpleSize(free)}. Резерв — {Catalog.SimpleSize(Storage.Reserve)}.");
            workHint.Foreground=B(low?Gold:Sub);
            if(low)PauseButton();
        }
        else if(m.Unit==ProgressUnit.Scan&&workHint!=null)workHint.Text=auxiliary?L.S("Проверка не меняет файлы игры."):L.S("Сверяю, что уже сжато на диске. Готовые файлы пропущу.");
        else if(CanFold&&workHint!=null)workHint.Text=m.Prior>0?
            L.F($"До запуска уже обработано {Size(m.Prior)}. Это учтено в общем прогрессе."):
            L.S("«В фон» откроет меню. «Пауза» сохранит текущий этап.");
        }
        if(TaskbarItemInfo!=null){
            TaskbarItemInfo.ProgressValue=m.Ratio;
            TaskbarItemInfo.ProgressState=paused?TaskbarItemProgressState.Paused:
                unknown?TaskbarItemProgressState.Indeterminate:TaskbarItemProgressState.Normal;
        }
    }
    void QR(string? url)
    {
        if(current==null||current.Token.IsCancellationRequested)return;
        if(string.IsNullOrEmpty(url)){if(workHeader==null)ProgressView();return;}
        StopPulse();
        workHeader=null;
        var c=Dialog(L.S("Вход через Steam Guard"),716,454,locked:true);
        byte[] data=PngByteQRCodeHelper.GetQRCode(url,QRCodeGenerator.ECCLevel.M,8);
        using var stream=new MemoryStream(data);
        BitmapImage png=new();png.BeginInit();png.CacheOption=BitmapCacheOption.OnLoad;
        png.StreamSource=stream;png.EndInit();png.Freeze();
        c.Box(29,87,254,254,"#FFFFFF",12);
        var q=c.At(new Image{Source=png},37,95,238,238);
        RenderOptions.SetBitmapScalingMode(q,BitmapScalingMode.NearestNeighbor);
        c.Para(L.S("На телефоне открой приложение Steam, выбери щит Steam Guard и отсканируй этот код."),311,85,369,100,17,Text);
        c.Para(L.S("Подтверди вход только для своего устройства. Проверь название и регион."),311,198,369,77);
        c.T("ARK Lite · "+Environment.MachineName,311,282,366,15,Mint,600);
        c.T(L.S("Никому не отправляй этот код."),312,315,370,15,Gold,600);
        c.Action(L.S("Отменить вход"),30,378,654,48,StopCurrent,"close");
    }
    async void RunOperation(Func<Job,Task<Action>> run,bool extra=false,bool pausable=true,Operation kind=Operation.Other)
    {
        if(Busy()||preview)return;
        operation=kind;summaryNotice=null;Brand();
        auxiliary=extra;allowPause=pausable;monitor.Stop();
        latest=null;
        Job? j=null;
        var screen=new MeterDisplay(show=>Dispatcher.InvokeAsync(show,System.Windows.Threading.DispatcherPriority.Background),
            m=>{if(current==j)ShowMeter(m);});
        j=new Job(screen.Post,style.Limit,style.Cpu);
        current=j;
        System.Windows.Threading.DispatcherTimer? rateTimer=null;
        if(style.Limit>0&&kind is Operation.Compress or Operation.Restore or Operation.PackingOther or Operation.UnpackingOther){
            rateTimer=new(System.Windows.Threading.DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(500)};
            rateTimer.Tick+=(_,_)=>{if(current==j)ShowRateWait(j.RateWait);};
            rateTimer.Start();
        }
        TaskbarItemInfo??=new TaskbarItemInfo();
        bool browse=kind==Operation.Browse;
        if(browse){Page.IsEnabled=false;escape=null;}
        else ProgressView();
        Action? done=null;Exception? error=null;bool jCancelled=false;
        try{
            var result=Task.Run(()=>run(j));
            // A cached catalog may be ready in a single frame. Keep its parent
            // visible and show a cancellable dialog only for a slower disk.
            if(browse&&!result.IsCompleted){
                await Task.WhenAny(result,Task.Delay(160));
                if(!result.IsCompleted){Page.IsEnabled=true;ProgressView();}
            }
            done=await result;
        }
        catch(Exception e){error=e;}
        finally{
            rateTimer?.Stop();rateStatus=null;quietStatus=null;
            if(browse)Page.IsEnabled=true;
            current=null;waitingSteam=false;latest=null;
            TaskbarItemInfo.ProgressState=TaskbarItemProgressState.None;
            StopPulse();
            workHeader=workDetail=workAmount=workFraction=workSaved=workSpeed=workTime=workTimeCaption=workCaption=workNote=workHint=null;
            pauseArea=null;bar=glow=null;cancelButton=null;
            jCancelled=j.Token.IsCancellationRequested;j.Dispose();
            if(exitAfter)Close();
        }
        if(exitAfter)return;
        if(operation is Operation.AsaPatch or Operation.AsaConsent)ReadAsaChoice();
        if(jCancelled&&operation is Operation.Starting or Operation.Analyze or Operation.Browse){error=new OperationCanceledException();done=null;}
        if(error!=null){
            if(!extra)scan=null;
            if(!extra&&operation!=Operation.Analyze&&auto){auto=false;SavePreferences();}
            try{Refresh();}catch(Exception){}
            if(!folded)Draw();
            if(operation==Operation.AsaConsent){
                void Back()=>AsaOptions(Dismiss);
                if(error is OperationCanceledException)Back();
                else Info(L.S("Автообновление ASA"),Program.SafeError(error),Back);
            }else if(operation==Operation.AsaPatch){
                Action after=OpenAsa;
                if(error is OperationCanceledException){var note=Stopped();Info(note.Title,note.Body,after);}
                else Info(L.S("Не удалось завершить"),Program.SafeError(error),after);
            }else if(error is OperationCanceledException){
                var note=Stopped();
                OperationMessage(note.Title,note.Body);
            }else if(folded)OperationMessage(L.S("Не удалось завершить"),Program.SafeError(error));
            else Fault(error);
        }else{
            if(browse){if(livePaint!=null)monitor.Start();}
            else if(!folded&&operation!=Operation.Analyze)Draw();
            done?.Invoke();
        }
    }
}
