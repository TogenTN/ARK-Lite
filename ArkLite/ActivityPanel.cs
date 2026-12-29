using System.Windows;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed partial class Launcher
{
    SpaceReport? asaMeasured;
    static string EventName(GameEvent k)=>k switch{
        GameEvent.Compressed=>L.S("Сжатие ARK"),
        GameEvent.AutoCompressed=>L.S("Автосжатие"),
        GameEvent.Restored=>L.S("Снятие сжатия"),
        GameEvent.Measured=>L.S("Замер папки"),
        GameEvent.LauncherPatch=>L.S("Экономное обновление"),
        GameEvent.Installed=>L.S("Установка"),
        _=>L.S("Игра обновлена")
    };
    internal static GameEntry[] MergeMeasurements(GameEntry[] items,DiskLog log)
    {
        var result=new List<GameEntry>(items);
        foreach(var p in log.Samples){
            if(!p.Valid||items.Any(v=>!v.Asa&&v.Kind==GameEvent.Measured&&v.Build==p.Build&&v.Size==p.Disk&&v.Saved==p.Saved&&
                Math.Abs(v.When-p.Utc.Ticks)<TimeSpan.FromSeconds(2).Ticks))continue;
            result.Add(new(false,GameEvent.Measured,p.Utc.Ticks,p.Build,p.Saved,p.Disk));
        }
        return result.OrderByDescending(x=>x.When).Take(GameTimeline.Maximum).ToArray();
    }
    void ActivityView()=>ActivityPage(AsaLanding);
    void ActivityPage(bool asa,int index=0)
    {
        var entries=timeline.For(asa).Items;
        if(!asa&&lastInventory is {} existing)entries=MergeMeasurements(entries,existing);
        var c=Dialog(L.S("История"),826,636);
        Switch(c,30,76,388,"Evolved","Ascended",asa,value=>ActivityPage(value));
        if(!asa&&lastInventory is {Samples.Length:>0} log)
            c.Action(L.S("История замеров"),513,76,283,42,()=>HistoryView(log,()=>ActivityPage(false)),"disk",false,true,Mint);
        else if(asa&&deskGame is {Ready:true} game)
            c.Action(L.S("Измерить папку"),513,76,283,42,()=>MeasureAsa(game),"scan",false,true,Mint);
        c.T(L.S("Обновления и экономия места на этом ПК"),32,140,753,15,Sub,550);
        if(entries.Length==0){
            c.Icon("clock",389,260,48,Mint);
            c.T(timelineFault?L.S("История замеров недоступна."):L.S("Здесь появятся новые обновления, замеры и сжатия."),46,339,734,17,Text,600,TextAlignment.Center);
        }
        const int perPage=5;
        int i=0;
        foreach(var entry in entries.Skip(index*perPage).Take(perPage)){
            var row=c.Sheet(30,179+71*i++,766,62);
            var stamp=new DateTime(entry.When,DateTimeKind.Utc).ToLocalTime();
            row.Icon(entry.Kind is GameEvent.Installed or GameEvent.Updated or GameEvent.LauncherPatch?"download":
                entry.Kind==GameEvent.Measured?"scan":"disk",18,20,22,Mint);
            row.T(EventName(entry.Kind),55,8,290,16,Text,600);
            row.T(stamp.ToString("g",L.Culture),55,32,273,14,Sub);
            if(entry.Build>0)row.T(L.F($"Сборка {entry.Build}"),329,19,175,15,Sub);
            string saved=Catalog.SimpleSize(entry.Saved);
            string value=entry.Kind switch{
                GameEvent.Measured or GameEvent.Installed=>Catalog.SimpleSize(entry.Size),
                GameEvent.Compressed or GameEvent.AutoCompressed=>"−"+saved,
                GameEvent.Restored=>"+"+saved,
                _=>""
            };
            bool withSize=entry.Kind is GameEvent.Measured or GameEvent.Installed;
            row.T(value,518,withSize?7:17,226,17,entry.Kind==GameEvent.Restored?Gold:Mint,650,TextAlignment.Right);
            if(withSize)row.T(L.S("Экономия ")+saved,518,32,226,14,Sub,500,TextAlignment.Right);
        }
        c.Rule(30,547,765);
        c.Pager(index,entries.Length,perPage,26,570,n=>ActivityPage(asa,n));
        if(timelineFault)c.T(L.S("История замеров недоступна."),219,575,367,15,Gold);
        c.Action(L.S("Готово"),593,562,202,50,Dismiss,"check",true);
    }

    void MeasureAsa(AsaInstall game)
    {
        if(Busy())return;
        void Present(SpaceReport result){
            if(result.Skipped==0&&result.Files>0){
                asaMeasured=result;
                AddEvent(true,GameEvent.Measured,game.Build,result.Saved,result.OnDisk);
            }
            if(!folded)Draw();
            OperationMessage(L.S("Готово"),"",()=>ReportAsaSpace(result));
        }
        if(preview){Present(new(331,372124472279,358800000000,0));return;}
        RunOperation(job=>{
            if(!game.Ready||game.Lib.IsTransferring||Delta.PatchLedger.Pending(game.Lib))
                throw new IOException(L.S("Дождись завершения загрузок Steam."));
            var report=SpaceReport.Read(game.Root,job,quiet);
            if(AsaInstall.Read(game.Lib)?.Mark!=game.Mark||game.Lib.IsTransferring)throw new IOException(L.S("Файл изменился. Повтори анализ."));
            return Task.FromResult<Action>(()=>Present(report));
        },extra:true,kind:Operation.Analyze);
    }
    void ReportAsaSpace(SpaceReport s)
    {
        var c=Dialog("Ascended   ·   "+L.S("На диске"),670,435);
        c.T(L.F($"Проверено файлов — {s.Files:N0}"),32,76,606,16,Sub);
        c.T(L.S("Без сжатия · оценка"),32,131,293,15,Sub);
        c.T(Catalog.SimpleSize(s.Plain),31,163,292,28,Text,650);
        c.Icon("arrow",303,173,22,Mint);
        c.T(L.S("На диске"),365,131,273,15,Sub);
        c.T(Catalog.SimpleSize(s.OnDisk),364,163,275,28,Mint,650);
        c.T(L.F($"Экономия {Catalog.SimpleSize(s.Saved)} · {s.Percent:0.#}%"),32,224,599,19,Mint,600);
        c.Para(s.Skipped>0?L.F($"Неполный замер. Пропущено файлов или папок — {s.Skipped:N0}. Файлы не изменялись."):
            L.S("Здесь учтена вся папка ARK, включая моды и сохранения. Размер без сжатия рассчитан по файлам. Игра не изменена."),
            32,270,603,70,15,s.Skipped>0?Gold:Sub);
        c.Action(L.S("История"),30,357,208,48,()=>ActivityPage(true),"clock");
        c.Action(L.S("Готово"),436,357,202,48,Dismiss,"check",true);
    }
}
