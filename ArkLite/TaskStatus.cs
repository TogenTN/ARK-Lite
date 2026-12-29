using System.Windows;
using System.Windows.Controls;
using static ArkLite.Ui;
namespace ArkLite;

internal enum Operation { Other, Analyze, Compress, Restore, Watch, Staged, Starting, PackingOther, UnpackingOther, AsaPatch, AsaConsent, Browse }

internal sealed partial class Launcher
{
    Operation operation;
    bool folded;
    Canvas? statusSlot;
    TextBlock? statusText;
    Border? statusBar;
    Button? cancelButton;
    (string Title,string Body,Action? Open)? summaryNotice;
    bool CanFold=>operation is Operation.Compress or Operation.Restore or Operation.Analyze;
    string TaskTitle=>operation switch{
        Operation.Analyze=>L.S("Проверка ARK"),
        Operation.Compress=>L.S("Сжатие ARK"),
        Operation.Restore or Operation.UnpackingOther=>L.S("Снятие сжатия"),
        Operation.PackingOther=>L.S("Сжатие файлов"),
        Operation.Watch=>L.S("Ожидание Steam"),
        Operation.Staged=>L.S("Скачивание со сжатием"),
        Operation.AsaPatch=>L.S("Экономное обновление"),
        Operation.AsaConsent=>L.S("Автообновление ASA"),
        Operation.Starting=>L.S("Запуск сервера"),
        _=>L.S("Ход операции")};
    string StopLabel=>operation switch{
        Operation.Watch or Operation.Starting=>L.S("Прекратить ожидание"),
        Operation.Compress or Operation.PackingOther=>L.S("Остановить сжатие"),
        Operation.Analyze=>L.S("Остановить проверку"),
        _=>L.S("Остановить")};
    (string Title,string Body) Stopped()=>operation switch{
        Operation.AsaPatch=>(L.S("Операция остановлена"),L.S("Открой раздел Ascended. Если обновление началось, продолжи его или верни прежнюю версию до запуска Steam.")),
        Operation.Compress or Operation.PackingOther=>(L.S("Сжатие остановлено"),L.S("Сжатые файлы остались на диске. При следующем запуске обработаю только оставшиеся файлы.")),
        Operation.Analyze=>(L.S("Проверка остановлена"),L.S("Проверка не меняет файлы игры.")),
        Operation.Restore or Operation.UnpackingOther=>(L.S("Распаковка остановлена"),L.S("Уже распакованные файлы остались без сжатия.")),
        Operation.Watch=>(L.S("Ожидание завершено"),L.S("Загрузкой управляет Steam. Поставить её на паузу можно в разделе «Загрузки».")),
        Operation.Staged=>(L.S("Установка остановлена"),L.S("Готовые файлы сохранены. Чтобы продолжить, выбери те же карты и режим.")),
        Operation.Starting=>(L.S("Ожидание завершено"),L.S("Запущенный сервер продолжит работу. Подключиться можно на странице сервера.")),
        _=>(L.S("Операция остановлена"),L.S("Действие остановлено. Проверь текущий статус в разделе."))};
    void Brand()
    {
        if(statusSlot is not {} slot)return;
        slot.Children.Clear();statusText=null;statusBar=null;
        if(folded||summaryNotice!=null){
            var btn=slot.Hit(folded?L.S("Показать прогресс"):summaryNotice!.Value.Title,13,8,192,42,ShowJob,Deep,Line);
            var f=btn.Face();
            f.Icon(folded?"pulse":"check",11,11,20,Mint);
            statusText=f.T("",39,9,143,14,Mint,650);
            statusBar=f.Box(11,36,0,2,Mint,1);
            UpdateChip();
            btn.ToolTip=folded?L.S("Показать прогресс"):summaryNotice?.Title;
            return;
        }
        if(AsaBadge(slot))return;
        slot.Logo(24,14,29);
        slot.T("ARK",62,14,46,19,Text,800);slot.T("LITE",106,14,56,19,Mint,800);
        slot.Box(155,16,60,26,"#1A2731",7);
        slot.T(ReleaseNumber.Current.Badge,155,18,60,14,Sub,650,TextAlignment.Center).Hint(ReleaseNumber.Current.Tag);
    }
    void UpdateChip()
    {
        if(statusText==null||statusBar==null)return;
        string act=current?.IsPaused==true?L.S("Пауза"):operation==Operation.Analyze?L.S("Проверка"):
            operation==Operation.Restore?L.S("Распаковка"):L.S("Сжатие");
        statusText.Text=!folded?summaryNotice?.Title??L.S("Готово"):
            (act+(latest is {Unit:ProgressUnit.Scan,Files:>0}?"  "+latest.Files.ToString("N0",L.Culture):
            latest?.Total>0&&latest.Unit!=ProgressUnit.Scan?"  "+(latest.Ratio*100).ToString("0.0",L.Culture)+"%":" …"));
        statusBar.Width=folded&&latest?.Unit!=ProgressUnit.Scan?170*(latest?.Ratio??0):0;
    }
    void FoldJob()
    {
        if(!CanFold||current==null&&!preview||current?.Token.IsCancellationRequested==true)return;
        folded=true;
        StopPulse();
        workHeader=null;Dismiss();Draw();
    }
    void ShowJob()
    {
        if(folded){folded=false;Brand();ProgressView();return;}
        if(summaryNotice is {} note){
            summaryNotice=null;Brand();
            if(note.Open!=null)note.Open();else Info(note.Title,note.Body);
        }
    }
    bool Busy()
    {
        if(!folded&&current==null)return false;
        if(folded)ShowJob();
        return true;
    }
    // A completed task must not close another dialog or discard a half-edited form.
    void OperationMessage(string title,string message,Action? open=null)
    {
        if(!folded){if(open!=null)open();else Info(title,message);return;}
        folded=false;summaryNotice=(title,message,open);Brand();
        if(page!=Deck.Game)return;
        if(modal.Visibility==Visibility.Visible)refreshAfterDialog=true;
        else Draw();
    }
    void SwitchToCompression(Job job)
    {
        job.Token.ThrowIfCancellationRequested();
        operation=Operation.Compress;waitingSteam=false;latest=null;
        ProgressView();
    }
}
