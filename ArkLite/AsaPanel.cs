using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PatchLedger=ArkLite.Delta.PatchLedger;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed partial class Launcher
{
    static void OpenSteamAsa()=>SteamFiles.Open("steam://nav/games/details/2399830");
    void OpenAsa()=>OpenAsaSection(false);
    void OpenAsaUpdates()=>OpenAsaSection(true);
    void OpenAsaSection(bool updates,Action<AsaList>? route=null)
    {
        if(Busy())return;
        void Show(AsaList list){
            if(AsaLanding){
                SetDesk(list.Game);deskRequest++;loadingDesk=false;deskScanFailed=false;deskList=list;
                refreshAfterDialog=true;
            }
            if(route!=null)route(list);else if(updates)AsaUpdates(list);else AsaHome(list);
        }
        if(preview){
            if(AsaLanding&&deskRecover){AsaRecovery(DemoAsa().Game.Lib);return;}
            if(AsaLanding&&deskGame==null){AsaSetup();return;}
            var sample=DemoAsa();
            if(AsaLanding&&deskGame!=null)sample=sample with{Report=sample.Report with{Game=deskGame}};
            Show(sample);return;
        }
        var steam=SteamFiles.Root();
        var libs=SteamFiles.Libraries(steam);
        if(steam==null){Info("ARK: Survival Ascended",L.S("Нужен клиент Steam для Windows"));return;}
        var pending=libs.Select(l=>l.For(AsaInstall.Id)).FirstOrDefault(PatchLedger.Pending);
        if(pending!=null){AsaRecovery(pending);return;}
        var game=AsaInstall.Find(libs);
        if(game==null){
            var delivering=AsaDelivery.FindPending(libs);
            if(delivering!=null){AsaFinishInstall(delivering);return;}
            AsaSetup();return;
        }
        ReadPanel(job=>{
            var report=AsaCompare.Scan(game,steam,job.Token,(n,total)=>
                job.Report(new("ARK: Survival Ascended",L.S("Сравниваю обновления Steam"),n,total,Unit:ProgressUnit.Files),n==0||n==total));
            var status=AsaFiles.Inspect(report,job.Token);
            return Task.FromResult<Action>(()=>Show(status));
        },false);
    }
    static void AsaMetric(Canvas canvas,double left,double width,string name,string value,string color)
    {
        canvas.T(name,left,17,width,14,Sub,550);
        canvas.T(value,left-1,45,width,26,color,700);
    }
    void AsaHome(AsaList list)
    {
        var game=list.Game;
        if(!preview&&PatchLedger.Pending(game.Lib)){AsaRecovery(game.Lib);return;}
        var c=Dialog("ARK: Survival Ascended",976,684);
        asaPassive=()=>AsaHome(list);
        c.Action(L.S("Открыть в Steam"),642,17,202,44,()=>{if(!preview)OpenSteamAsa();},"external",false,true,Sub);
        c.Tool(L.S("Обновить"),"refresh",851,18,46,44,OpenAsa);
        var scene=c.Panel(30,78,916,152);
        scene.Scene(2,0,0,916,152,13);
        scene.At(new Border{CornerRadius=new(13),Background=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,0),
            GradientStops={new GradientStop(B("#EE071420").Color,0),new GradientStop(B("#9C081521").Color,.48),new GradientStop(B("#080F1E20").Color,1)}}},0,0,916,152);
        bool idle=preview||!game.Lib.IsTransferring;
        bool ready=idle&&game.Ready&&!AsaNew(game),announced=idle&&!ready&&game.CanPlan;
        scene.Dot(25,28,9,ready?Mint:Gold);
        scene.T((ready?L.S("Установлено"):announced?L.S("Доступно обновление"):L.S("Проверь состояние игры в Steam."))+"    ·    "+game.Lib.Short+"    ·    "+game.Build,44,21,565,16,Text,600);
        scene.Action(ready?L.S("Играть"):announced?L.S("Обновления"):L.S("Открыть загрузки"),23,71,194,56,()=>AsaPlay(list),ready?"play":"download",true,fs:18);
        scene.Action(L.S("Папка игры"),232,71,181,56,()=>Reveal(game.Root),"folder");
        var metrics=c.Panel(31,232,914,96);
        AsaMetric(metrics,6,271,L.S("Размер по Steam"),Catalog.SimpleSize(game.Size),Text);
        AsaMetric(metrics,305,287,L.S("Свободно на диске"),Catalog.SimpleSize(preview?978_000_000_000:game.Lib.Free),Mint);
        AsaMetric(metrics,620,283,L.S("Экономия ARK Lite"),Catalog.SimpleSize(list.Saved),Mint);
        void Item(int column,int row,string title,string detail,string icon,Action go,string color=Mint)
            =>c.Tile(title,detail,icon,30+column*465,333+row*108,451,96,go,color);
        int replaced=list.Files.Count(x=>x.Replaced);
        string updateHint=AsaNew(game)?L.S("Доступно обновление"):AsaFor(game)?
            asaChoice!.Paused?L.S("Пауза"):AsaModeLabel(asaChoice.Mode):L.S("Проверка версии и автообновление");
        Item(0,0,L.S("Обновления"),updateHint,"refresh",()=>AsaUpdates(list),AsaNew(game)?Gold:Mint);
        Item(1,0,L.S("Сжатие и восстановление"),replaced>0?L.F($"После сжатия Steam заменил файлов — {replaced}"):
            L.S("Проверить файлы после обновления"),"disk",()=>AsaPacking(list));
        Item(0,1,L.S("Карты"),L.F($"Установлено карт — {1+list.Report.Maps.Length}"),"maps",()=>AsaMaps(list),"#8BD2FF");
        Item(1,1,L.S("Сохранения"),L.S("Создать копию или вернуть мир"),"save",()=>AsaSaves(list),"#8BD2FF");
        Item(0,2,L.S("Моды"),L.S("Мои моды и набор для сервера"),"package",()=>AsaMods(list),"#FFCD95");
        Item(1,2,L.S("Локальный сервер"),L.S("Выбрать карту и настроить рейты"),"rack",()=>AsaHost(list),"#FFCD95");
    }
    void AsaPlay(AsaList list)
    {
        var game=list.Game;
        if(preview){if(AsaNew(game)||!game.Ready&&game.CanPlan)AsaUpdates(list);return;}
        if(Busy())return;
        var launch=game.PlanLaunch();
        if(launch.Step==AsaPlayStep.Play&&AsaFor(game)){
            if(AsaNew(game)){AsaUpdates(list);return;}
            if(asaChoice?.Paused!=true&&(asaChecked==null||DateTimeOffset.UtcNow-asaChecked>=AsaSchedule.Interval||
                asaReport.Phase is AsaPhase.Waiting or AsaPhase.Offline or AsaPhase.Playing or AsaPhase.SteamTransfer)){
                CheckAsaUpdate(list,play:true);return;
            }
        }
        if(launch.SteamUri is {} uri){SteamFiles.Open(uri);return;}
        switch(launch.Step){
            case AsaPlayStep.RecoverPatch: AsaRecovery(game.Lib);break;
            case AsaPlayStep.RecoverWorld: AsaResumeWorld(list,launch.Pending!);break;
            case AsaPlayStep.Updates: AsaUpdates(list);break;
            case AsaPlayStep.Running: Info(L.S("ARK уже работает"),L.S("Переключись в окно ARK."),()=>AsaHome(list));break;
            default: OpenAsa();break;
        }
    }
    void AsaMaps(AsaList list)
    {
        void Back()=>AsaHome(list);
        var c=Dialog(L.S("Карты")+"   ·   Ascended",938,668,Back);
        c.Para(L.S("Зелёным отмечены установленные карты. Выбери карту, чтобы открыть её в Steam."),30,71,870,50,15);
        int i=0;
        foreach(var p in AsaCatalog.Packs){
            var item=list.Game.Depots.FirstOrDefault(d=>d.Id==p.Depot);
            AsaMapButton(c,p.Title,item?.Size??p.Size(Branch.Public),i++,item!=null,()=>{
                if(preview)return;
                if(p.Dlc==0)OpenSteamAsa();
                else SteamFiles.Open("steam://store/"+p.Dlc.ToString(CultureInfo.InvariantCulture));
            },item==null);
        }
        c.Para(L.S("В Steam открой свойства Ascended и раздел DLC. Сними галочки у ненужных карт. Сохранения лучше скопировать заранее."),31,490,866,72);
        c.Action(L.S("Назад"),30,586,147,50,Back,"back");
        c.Action(L.S("Новая установка"),191,586,213,50,()=>AsaSetup(list),"download");
        c.Action(L.S("Место для обновлений"),418,586,268,50,()=>AsaMapPlan(list,[]),"disk");
        c.Action(L.S("Открыть в Steam"),700,586,208,50,()=>{if(!preview)OpenSteamAsa();},"external",true);
    }
    static void AsaMapButton(Canvas c,string label,long bytes,int index,bool selected,Action click,bool choosing=false)
    {
        int x=30+(index%2)*446,y=125+(index/2)*58;
        var f=c.Hit(label,x,y,432,50,click,selected?Deep:Card,selected?Mint:Line).Face();
        f.Mark(15,15,selected);
        f.T(label,48,13,236,16,selected?Mint:Text,600);
        f.T((choosing?"≈ ":"")+Catalog.SimpleSize(bytes),282,14,135,14,Sub,500,TextAlignment.Right);
    }
    void AsaMapPlan(AsaList list,HashSet<uint> disabled,long? goal=null)
    {
        var report=list.Report;var maps=report.Maps;
        void Back()=>AsaHome(list);
        if(maps.Length==0){
            Info(L.S("Место для обновлений"),L.S("Дополнительные карты не найдены. Если места мало, открой хранилище Steam и перенеси другую игру на свободный диск."),Back);
            return;
        }
        void Render()=>AsaMapPlan(list,disabled,goal);
        var c=Dialog(L.S("Место для обновлений"),938,683,Back);
        c.Para(L.S("Отметь карты, которыми не пользуешься. Это только расчёт. Игра и сохранения останутся на месте."),31,66,867,54,15);
        int i=0;
        foreach(var row in maps){
            var d=row.Depot;
            AsaMapButton(c,d.Map!,row.Space,i++,disabled.Contains(d.Id),()=>{if(!disabled.Add(d.Id))disabled.Remove(d.Id);Render();});
        }
        var plan=report.Plan(disabled);
        var s=c.Sheet(30,425,878,96);
        AsaMetric(s,20,249,L.S("Можно освободить"),"≈ "+Catalog.SimpleSize(plan.Space),Mint);
        AsaMetric(s,298,263,L.S("Прошлая обработка"),report.Changed is long prev?Catalog.SimpleSize(prev):"—",Sub);
        AsaMetric(s,585,279,L.S("Было бы без этих карт"),plan.WorkAfter is long after?Catalog.SimpleSize(after):"—",Text);
        if(goal is long target)c.T(L.S("Цель")+"  "+DiskRoom.Missing(target)+"   ·   "+
            (plan.Space<target?L.F($"Нужно освободить ещё {DiskRoom.Missing(target-plan.Space)}"):L.S("По оценке, выбранных карт хватит.")),31,535,874,15,plan.Space<target?Gold:Mint,550);
        else if(report.Changed==null)c.T(L.S("В кэше Steam нет двух сопоставимых версий."),31,535,860,14,Gold,500);
        else c.T(L.S("Сравнение двух версий из кэша Steam. Следующее обновление может отличаться."),31,535,874,14,Sub,500);
        c.Action(L.S("Назад"),30,600,136,52,Back,"back");
        c.Action(L.S("Подобрать карты"),181,600,223,52,()=>AsaMapGoal(list,Render),"maps");
        c.Action(L.S("Сбросить"),419,600,157,52,()=>AsaMapPlan(list,[],goal),"undo");
        c.Action(L.S("Как отключить в Steam"),591,600,317,52,()=>{
            var names=string.Join(", ",maps.Where(m=>disabled.Contains(m.Depot.Id)).Select(x=>x.Depot.Map));
            var screen=Dialog(L.S("Карты в Steam"),785,456,Render);
            screen.Para(L.S("Открой свойства Ascended в библиотеке Steam, выбери DLC и сними галочки с ненужных карт. Возврат карты потребует повторной загрузки."),30,76,725,90,16);
            screen.Para(names,30,183,725,92,17,Mint);
            screen.Para(L.S("Сохрани копию миров. После изменений дождись окончания загрузок и нажми «Обновить» в ARK Lite."),30,281,727,70,15,Sub);
            screen.Action(L.S("Назад"),30,374,192,50,Render,"back");
            screen.Action(L.S("Обновить"),238,374,198,50,OpenAsa,"refresh");
            screen.Action(L.S("Открыть в Steam"),452,374,303,50,()=>{if(!preview)OpenSteamAsa();},"external",true);
        },"external",true);
    }
    void AsaMapGoal(AsaList list,Action back)
    {
        var report=list.Report;
        var c=Dialog(L.S("Подобрать карты"),646,385,back);
        var max=report.Maps.Sum(m=>m.Space);
        var box=c.Field(L.S("Сколько ГБ не хватает для обновления?"),Math.Clamp(max/1_000_000_000,1,50).ToString(),30,83,585,10);
        var hint=c.T("",31,182,581,15,Sub,400,TextAlignment.Left,99,true);
        var selected=new HashSet<uint>();
        long need=0;
        var go=c.Action(L.S("Показать карты"),282,301,333,52,()=>AsaMapPlan(list,selected,need),"maps",true);
        void Show(){
            bool valid=DiskRoom.TryAmount(box.Text,out need);
            go.IsEnabled=valid;go.Opacity=valid?1:.5;
            if(!valid){hint.Text=L.S("Введи объём от 0,001 ГБ.");return;}
            selected=report.Suggest(need);
            hint.Text=need>max?L.F($"Все дополнительные карты займут {Catalog.SimpleSize(max)}. Остальное место можно освободить через хранилище Steam."):
                L.F($"Предлагаю карт — {selected.Count}. Можно освободить {Catalog.SimpleSize(report.Plan(selected).Space)}. Ты сможешь изменить выбор.");
        }
        c.Action(L.S("Назад"),30,301,235,52,back,"back");
        box.TextChanged+=(_,_)=>Show();Show();
        if(!preview){box.Focus();box.SelectAll();}
    }
    void AsaPacking(AsaList list)
    {
        void Back()=>AsaHome(list);
        if(!list.Game.Ready){Info("ARK: Survival Ascended",L.S("Steam изменил состояние установки. Дождись завершения обновления и продолжи."),Back);return;}
        var c=Dialog(L.S("Сжатие и восстановление"),830,614,Back);
        c.Para(L.S("После обновления Steam может заменить сжатые файлы. Уже обработанные файлы пропускаются."),30,73,770,64,16);
        void Row(AsaAction action,string title,string caption,string icon,int y)
        {
            var rows=list.Select(action);
            string amount=Catalog.SimpleSize(rows.Sum(x=>action==AsaAction.Restore?x.Saved:x.Size));
            var b=c.Tile(title+"   ·   "+amount,caption,icon,30,y,770,98,()=>ConfirmAsa(list,action));
            if(rows.Length==0){b.IsEnabled=false;b.Opacity=.57;}
        }
        Row(AsaAction.Quick,L.S("Быстрое сжатие"),L.S("Небольшие пакеты и индексы. Проверка до и после сжатия."),"fast",148);
        Row(AsaAction.Space,L.S("Большие пакеты"),L.S("Освободить место, занятое нулевыми блоками. Долгая проверка."),"disk",258);
        Row(AsaAction.Restore,L.S("Снять сжатие"),L.S("Вернуть место файлам, обработанным ARK Lite."),"undo",368);
        c.Para(list.Report.Packages.Length==0?L.S("Списки файлов Steam недоступны. Проверь установку игры в Steam."):
            L.S("Рядом с кнопками показан объём обработки. При восстановлении указано, сколько места вернётся файлам."),31,486,765,56,14,Sub);
        c.Action(L.S("Назад"),30,540,232,46,Back,"back");
        if(list.Select(AsaAction.Space).Length>0)
            c.Action(L.S("Проверить файлы"),276,540,266,46,()=>AsaCheckFiles(list,()=>AsaPacking(list)),"check");
        c.Action(L.S("Обновить"),556,540,244,46,OpenAsa,"refresh");
    }
    void ConfirmAsa(AsaList list,AsaAction action)
    {
        var files=list.Select(action);
        if(files.Length==0)return;
        string amount=Catalog.SimpleSize(files.Sum(f=>f.Size));
        var text=action switch{
            AsaAction.Quick=>L.F($"Проверить и сжать подходящие файлы объёмом {amount}? Во время работы нужен запас места под один файл."),
            AsaAction.Space=>L.F($"Проверить {amount} и убрать только пустые блоки? Это может занять несколько часов. Полная копия не создаётся. После начала записи остановка дождётся проверки текущего файла."),
            _=>L.F($"Снять сжатие ARK Lite? Файлам понадобится ещё примерно {Catalog.SimpleSize(files.Sum(f=>f.Saved))}.")
        };
        Question("ARK: Survival Ascended",text+"\n\n"+L.S("Закрой игру и сервер. Дождись завершения загрузок Steam и не запускай игру до конца проверки."),L.S("Продолжить"),()=>{
            if(preview||Busy())return;
            var libs=SteamFiles.Libraries(SteamFiles.Root()).ToArray();
            Outcome? result=null;
            Feature(job=>result=AsaFiles.Apply(list,action,libs,job),()=>{
                InvalidateDesk();
                AddEvent(true,action==AsaAction.Restore?GameEvent.Restored:GameEvent.Compressed,
                    list.Game.Build,Math.Abs(result!.Saved));
                var delta=Catalog.SimpleSize(Math.Abs(result.Saved));
                Info(L.S("Готово"),action==AsaAction.Restore?L.F($"Восстановлено файлов — {result.Changed}. Занято ещё {delta}."):
                    L.F($"Обработано файлов — {result.Changed}. Освобождено {delta}."),OpenAsa);
            });
        },()=>AsaPacking(list));
    }
}
