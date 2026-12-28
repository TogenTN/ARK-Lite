using System.Windows;
using System.Windows.Controls;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed partial class Launcher
{
    static void OpenSteamAsa()=>SteamFiles.Open("steam://nav/games/details/2399830");
    void OpenAsa()
    {
        if(Busy())return;
        if(preview){AsaHome(DemoAsa());return;}
        var steam=SteamFiles.Root();
        var libs=SteamFiles.Libraries(steam);
        if(steam==null){Info("ARK: Survival Ascended",L.S("Нужен клиент Steam для Windows"));return;}
        var game=AsaInstall.Find(libs);
        if(game==null){AsaSetup();return;}
        WorkTask(job=>{
            var report=AsaCompare.Scan(game,steam,job.Token,(n,total)=>
                job.Report(new("ARK: Survival Ascended",L.S("Сравниваю обновления Steam"),n,total,Unit:ProgressUnit.Files),true));
            var status=AsaFiles.Inspect(report,job.Token);
            return Task.FromResult<Action>(()=>AsaHome(status));
        },false);
    }
    static void AsaMetric(Canvas canvas,double left,double width,string name,string value,string color)
    {
        canvas.T(name,left,17,width,14,Sub,550);
        canvas.T(value,left-1,45,width,26,color,700);
    }
    void AsaHome(AsaList list)
    {
        var game=list.Game;var report=list.Report;
        var c=Dialog("ARK: Survival Ascended",942,616);
        string size(long bytes)=>bytes>0?Catalog.SimpleSize(bytes):"—";
        c.T(game.Lib.Short+"    ·    Steam    ·    "+(game.Ready?L.S("Установлено"):L.S("Проверь состояние игры в Steam.")),31,68,590,15,game.Ready?Mint:Gold,550);
        c.Action(L.S("Обновить"),696,55,216,43,OpenAsa,"refresh",false,true,Mint);
        var stats=c.Sheet(30,112,882,102);
        AsaMetric(stats,22,252,L.S("Размер по Steam"),size(game.Size),Text);
        AsaMetric(stats,321,253,L.S("Свободно на диске"),size(preview?978_000_000_000:game.Lib.Free),Mint);
        AsaMetric(stats,606,263,L.S("Экономия ARK Lite"),Catalog.SimpleSize(list.Saved),Mint);
        c.T(game.Ready?L.S("Последний сеанс обновления"):L.S("Загрузки Steam"),31,239,686,19,Text,650);
        c.Action(L.S("Открыть загрузки"),668,229,244,44,()=>{if(!preview)SteamFiles.Open("steam://open/downloads");},"external",false,true,Sub);
        c.T(L.F($"Загрузка {size(game.Download)}   ·   Обработка {size(game.Stage)}"),31,279,870,18,Mint,600);
        c.Para(L.S("Steam собирает обновлённые пакеты рядом со старыми. Объём обработки может быть больше загрузки. Точный запас места определяет Steam."),31,315,870,62,15,Sub);
        var maps=report.Maps;
        c.Tile(L.S("Место для обновлений"),maps.Length==0?L.S("Проверить установленные карты"):
            L.F($"Дополнительные карты занимают {size(maps.Sum(x=>x.Depot.Size))}"),"maps",30,387,432,119,()=>AsaMapPlan(list,[]));
        int replaced=list.Files.Count(x=>x.Replaced);
        c.Tile(L.S("Сжатие и восстановление"),replaced>0?L.F($"После сжатия Steam заменил файлов — {replaced}"):
            L.S("Проверить файлы после обновления"),"disk",480,387,432,119,()=>AsaPacking(list),"#86C5FF");
        c.Action(L.S("Новая установка"),30,537,259,48,()=>AsaSetup(list),"download",false,true,Sub);
        c.Action(L.S("Открыть в Steam"),312,537,280,48,()=>{if(!preview)OpenSteamAsa();},"external");
        c.Action(game.Ready?L.S("Играть"):L.S("Проверить"),610,537,302,48,()=>{
            if(preview)return;
            if(AsaInstall.Read(game.Lib) is {Ready:true} currentGame&&currentGame.Mark==game.Mark)SteamFiles.Open("steam://run/2399830");
            else OpenAsa();
        },game.Ready?"play":"refresh",true);
    }
    static void AsaMapButton(Canvas c,string label,long bytes,int index,bool selected,Action click,bool choosing=false)
    {
        int x=30+(index%2)*446,y=125+(index/2)*58;
        var f=c.Hit(label,x,y,432,50,click,selected?Deep:Card,selected?Mint:Line).Face();
        f.Mark(15,15,selected);
        f.T(label,48,13,236,16,selected?Mint:Text,600);
        f.T((choosing?"≈ ":"")+Catalog.SimpleSize(bytes),282,14,135,14,Sub,500,TextAlignment.Right);
    }
    void AsaMapPlan(AsaList list,HashSet<uint> disabled)
    {
        var report=list.Report;var maps=report.Maps;
        void Back()=>AsaHome(list);
        if(maps.Length==0){
            Info(L.S("Место для обновлений"),L.S("Дополнительные карты не найдены. Если места мало, открой хранилище Steam и перенеси другую игру на свободный диск."),Back);
            return;
        }
        void Render()=>AsaMapPlan(list,disabled);
        var c=Dialog(L.S("Место для обновлений"),938,683,Back);
        c.Para(L.S("Отметь карты, которыми не пользуешься. Это только расчёт. Игра и сохранения останутся на месте."),31,66,867,54,15);
        int i=0;
        foreach(var row in maps){
            var d=row.Depot;
            AsaMapButton(c,d.Map!,d.Size,i++,disabled.Contains(d.Id),()=>{if(!disabled.Add(d.Id))disabled.Remove(d.Id);Render();});
        }
        var plan=report.Plan(disabled);
        var s=c.Sheet(30,425,878,96);
        AsaMetric(s,20,249,L.S("Можно освободить"),Catalog.SimpleSize(plan.Space),Mint);
        AsaMetric(s,298,263,L.S("Прошлая обработка"),report.Changed is long prev?Catalog.SimpleSize(prev):"—",Sub);
        AsaMetric(s,585,279,L.S("Было бы без этих карт"),plan.WorkAfter is long after?Catalog.SimpleSize(after):"—",Text);
        if(report.Changed==null)c.T(L.S("В кэше Steam нет двух сопоставимых версий."),31,535,860,14,Gold,500);
        else c.T(L.S("Сравнение двух версий из кэша Steam. Следующее обновление может отличаться."),31,535,874,14,Sub,500);
        c.Action(L.S("Назад"),30,600,136,52,Back,"back");
        c.Action(L.S("Подобрать карты"),181,600,223,52,()=>AsaMapGoal(list,Render),"maps");
        c.Action(L.S("Сбросить"),419,600,157,52,()=>AsaMapPlan(list,[]),"undo");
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
        var max=report.Maps.Sum(m=>m.Depot.Size);
        var box=c.Field(L.S("Сколько ГБ не хватает для обновления?"),Math.Clamp(max/1_000_000_000,1,50).ToString(),30,83,585,5);
        var hint=c.T("",31,182,581,15,Sub,400,TextAlignment.Left,99,true);
        var selected=new HashSet<uint>();
        var go=c.Action(L.S("Показать карты"),282,301,333,52,()=>AsaMapPlan(list,selected),"maps",true);
        void Show(){
            bool valid=int.TryParse(box.Text.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out int gb)&&gb>0&&gb<=99999;
            go.IsEnabled=valid;go.Opacity=valid?1:.5;
            if(!valid){hint.Text=L.S("Укажи целое число больше нуля.");return;}
            long need=gb*1_000_000_000L;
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
                var delta=Catalog.SimpleSize(Math.Abs(result!.Saved));
                Info(L.S("Готово"),action==AsaAction.Restore?L.F($"Восстановлено файлов — {result.Changed}. Занято ещё {delta}."):
                    L.F($"Обработано файлов — {result.Changed}. Освобождено {delta}."),OpenAsa);
            });
        },()=>AsaPacking(list));
    }
}
