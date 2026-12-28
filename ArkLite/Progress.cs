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
    TextBlock? workHeader,workDetail,workAmount,workFraction,workSaved,workSpeed,workTime,workCaption,workNote,workHint;
    Border? bar,glow;
    Canvas? pauseArea;
    bool waitingSteam,auxiliary,allowPause=true;
    Meter? latest;
    void ProgressView()
    {
        var c=Dialog(TaskTitle,686,498,locked:true);
        if(quiet&&!auxiliary){
            c.Icon("leaf",420,29,19,Mint);
            c.T(L.S("Щадящий режим"),448,27,149,14,Mint,600);
        }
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
        c.T(L.S("Осталось"),282,275,151,14,Sub,500);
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
        if(workHint!=null)workHint.Text=auxiliary?L.S("Обработка продолжится с текущего шага после снятия паузы."):L.S("При паузе или остановке лаунчер завершит проверку начатых файлов.");
        bool paused=current?.IsPaused==true;
        area.Action(paused?L.S("Продолжить"):L.S("Пауза"),0,0,CanFold?179:219,49,()=>{
            current?.Pause(!paused);
            if(latest!=null)ShowMeter(latest);
            PauseButton();
        },paused?"play":"pause",paused);
    }
    void StopCurrent()
    {
        if(current==null||current.Token.IsCancellationRequested)return;
        if(!auxiliary&&auto){auto=false;SavePreferences();}
        if(cancelButton!=null)cancelButton.IsEnabled=false;
        pauseArea?.Children.Clear();
        current.Cancel();
        if(workHeader!=null)workHeader.Text=L.S("Останавливаю операцию…");
    }
    void ShowMeter(Meter m)
    {
        latest=m;
        if(folded)UpdateChip();
        if(current?.Token.IsCancellationRequested==true)return;
        bool paused=current?.IsPaused==true;
        bool unknown=m.Total<=0||m.Unit==ProgressUnit.Scan;
        if(workHeader==null&&!folded)return;
        if(!folded){
        workHeader!.Text=paused?L.S("Пауза"):m.Title;workDetail!.Text=m.Detail;
        workDetail.ToolTip=m.Detail;
        bar!.Width=unknown?0:624*m.Ratio;
        bool pulse=unknown&&!paused&&!preview&&SystemParameters.ClientAreaAnimation;
        if(pulse!=(glow!.Visibility==Visibility.Visible)){
            glow.Visibility=pulse?Visibility.Visible:Visibility.Collapsed;
            glow.BeginAnimation(Canvas.LeftProperty,pulse?new DoubleAnimation(-140,624,TimeSpan.FromSeconds(1.8)){RepeatBehavior=RepeatBehavior.Forever}:null);
        }
        workAmount!.Text=unknown?"":m.Unit==ProgressUnit.Seconds?L.F($"{m.Done} / {m.Total} с"):m.Unit==ProgressUnit.Files ? L.F($"{m.Done:N0} из {m.Total:N0} файлов"):$"{Catalog.Space(m.Done)}   /   {Catalog.Space(m.Total)}";
        workFraction!.Text=unknown?"":$"{m.Ratio*100:0.0}%";
        workCaption!.Text=m.Network.HasValue?L.S("Сеть Steam"):m.Unit is ProgressUnit.Files or ProgressUnit.Scan?L.S("Проверка"):L.S("Обработка");
        workSpeed!.Text=paused?L.S("Пауза"):m.Unit==ProgressUnit.Seconds?"—":m.SpeedLabel;
        workTime!.Text=paused?"—":m.Remaining;
        bool showCount=m.Saved==0&&(m.Files>0||m.Unit==ProgressUnit.Files);
        workNote!.Text=showCount?L.S("Файлов"):m.Saved<0?L.S("Возвращено"):waitingSteam?m.Network.HasValue?L.S("Загружено"):L.S("Записано"):L.S("Освобождено");
        workSaved!.Text=showCount?(m.Unit==ProgressUnit.Files?m.Done:m.Files).ToString("N0"):
            m.Saved!=0?Catalog.Space(Math.Abs(m.Saved)):waitingSteam&&!unknown?Catalog.Space(m.Done):"—";
        if(m.Unit==ProgressUnit.Seconds){
            workCaption.Text=L.S("Тест в игре");workSpeed.Text="ARK";
            workNote.Text=L.S("Пик памяти ARK");workSaved.Text=Catalog.SimpleSize(m.SampleRam);
        }
        if(m.Unit==ProgressUnit.Scan&&workHint!=null)workHint.Text=auxiliary?"":L.S("Сверяю, что уже сжато на диске. Готовые файлы пропущу.");
        else if(CanFold&&workHint!=null)workHint.Text=m.Prior>0?
            L.F($"До запуска уже обработано {Catalog.Space(m.Prior)}. Это учтено в общем прогрессе."):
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
        glow?.BeginAnimation(Canvas.LeftProperty,null);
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
        j=new Job(m=>Dispatcher.InvokeAsync(()=>{if(current==j)ShowMeter(m);}));
        current=j;
        TaskbarItemInfo??=new TaskbarItemInfo();
        ProgressView();
        Action? done=null;Exception? error=null;bool jCancelled=false;
        try{done=await Task.Run(()=>run(j));}
        catch(Exception e){error=e;}
        finally{
            current=null;waitingSteam=false;latest=null;
            TaskbarItemInfo.ProgressState=TaskbarItemProgressState.None;
            glow?.BeginAnimation(Canvas.LeftProperty,null);
            workHeader=workDetail=workAmount=workFraction=workSaved=workSpeed=workTime=workCaption=workNote=workHint=null;
            pauseArea=null;bar=glow=null;cancelButton=null;
            jCancelled=j.Token.IsCancellationRequested;j.Dispose();
            if(exitAfter)Close();
        }
        if(exitAfter)return;
        if(jCancelled&&operation is Operation.Starting or Operation.Analyze){error=new OperationCanceledException();done=null;}
        if(error!=null){
            if(!extra)scan=null;
            if(!extra&&auto){auto=false;SavePreferences();}
            try{Refresh();}catch(Exception){}
            if(!folded)Draw();
            if(error is OperationCanceledException){
                var note=Stopped();
                OperationMessage(note.Title,note.Body);
            }else if(folded)OperationMessage(L.S("Не удалось завершить"),Program.SafeError(error));
            else Fault(error);
        }else{
            if(!folded)Draw();
            done?.Invoke();
        }
    }
}
