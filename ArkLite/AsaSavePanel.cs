using System.Windows.Controls;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed partial class Launcher
{
    static AsaShelf DemoShelf(Library lib,bool server)
    {
        string[] areas=server?["SavedArks"]:AsaWorlds.Solo;
        long now=DateTime.UtcNow.Ticks;
        var live=areas.Select((name,i)=>new AsaLive(new(lib,server,name),i==0?128408733L:1216664L,30-i*8,now-i*TimeSpan.TicksPerHour)).ToArray();
        return new(live,Enumerable.Range(0,7).Select(i=>new AsaCopy(live[i%areas.Length].Area,Guid.NewGuid(),
            now-(i+1)*TimeSpan.TicksPerHour,live[i%areas.Length].Bytes,5)).ToArray(),0);
    }
    void AsaResumeWorld(AsaList list,PendingWorld pending)
    {
        bool server=pending.Area.Server;
        var c=Dialog(L.S("Восстановление прервалось"),780,427,()=>AsaHome(list));
        c.T(pending.Area.Title,31,78,704,21,Mint,600);
        c.Para(L.S("Игра может создать пустой мир. Закрой игру и сервер, затем заверши восстановление. Лаунчер проверит обе версии и оставит прежнюю в копиях."),31,137,708,117,17);
        c.Para(L.S("Если хочешь выбрать другое сохранение, открой список копий."),31,259,705,62,15,Sub);
        c.Action(L.S("Все копии"),30,345,239,52,()=>AsaSaves(list,server,true),"save");
        c.Action(L.S("Завершить восстановление"),285,345,465,52,()=>{
            if(!preview)Feature(j=>AsaWorlds.Resume(pending,j),()=>Info(L.S("Готово"),L.S("Сохранения восстановлены."),()=>AsaSaves(list,server)));
        },"undo",true);
    }
    void AsaSaves(AsaList list,bool server=false,bool history=false)
    {
        if(preview){AsaSaveView(list,server,DemoShelf(list.Game.Lib,server),history);return;}
        ReadPanel(job=>{
            var lib=server?AsaServer.Find(SteamFiles.Libraries(SteamFiles.Root()))?.Lib:list.Game.Lib;
            if(lib==null||!Directory.Exists(server?Path.Combine(lib.Apps,"common",AsaServer.Folder):lib.Game))
                return Task.FromResult<Action>(()=>Info(L.S("Миры сервера"),L.S("Сначала установи выделенный сервер Ascended в Steam."),()=>AsaSaves(list)));
            if(!history&&AsaWorlds.Interrupted(lib,server) is {} pending)
                return Task.FromResult<Action>(()=>AsaResumeWorld(list,pending));
            var shelf=AsaWorlds.Inspect(lib,server,job.Token);
            return Task.FromResult<Action>(()=>AsaSaveView(list,server,shelf,history));
        },false);
    }
    void AsaSaveView(AsaList list,bool server,AsaShelf shelf,bool history,int page=0)
    {
        void Back()=>AsaHome(list);
        void Paint(int n)=>AsaSaveView(list,server,shelf,history,n);
        void ReloadHere()=>AsaSaves(list,server,history);
        void Copy(params AsaArea[] items)
        {
            if(preview||items.Length==0)return;
            Feature(job=>{foreach(var item in items)AsaWorlds.Create(item,job);},
                ()=>Info(L.S("Готово"),L.S("Копии созданы и проверены."),()=>AsaSaves(list,server,true)));
        }
        string Date(long ticks)=>new DateTime(ticks,DateTimeKind.Utc).ToLocalTime().ToString("g",L.Culture);
        var c=Dialog(L.S("Сохранения")+"   ·   Ascended",920,688,Back);
        c.Action(L.S("Моя игра"),30,78,168,45,()=>AsaSaves(list,false,history),"game",!server);
        c.Action(L.S("Сервер"),210,78,169,45,()=>AsaSaves(list,true,history),"rack",server);
        c.Action(L.S("Копии")+"   ·   "+shelf.Copies.Length,625,78,197,45,
            ()=>AsaSaveView(list,server,shelf,!history),"restore",history);
        c.Tool(L.S("Обновить"),"refresh",834,78,52,45,ReloadHere);
        c.T(history?L.S("Резервные копии"):L.S("Текущие сохранения"),31,148,640,19,Text,650);
        int count=history?shelf.Copies.Length:shelf.Live.Length;
        if(count==0)c.Para(history?L.S("Пока нет копий. Вернись к сохранениям и создай первую."):L.S("В этой папке ещё нет миров. Сначала сохрани игру."),31,264,849,90,17);
        for(int i=0;i<4&&page*4+i<count;i++){
            int idx=page*4+i;
            var copy=history?shelf.Copies[idx]:null;
            var live=history?null:shelf.Live[idx];
            var area=copy?.Area??live!.Area;
            var row=c.Sheet(30,193+i*80,860,71);
            row.Icon(history?"restore":"save",18,24,23,history?Gold:Mint);
            row.T(area.Title,57,10,275,17,Text,600);
            row.T(Date(copy?.Time??live!.Time),57,37,254,14,Sub);
            row.T(Catalog.SimpleSize(copy?.Size??live!.Bytes),343,23,163,16,Mint,600);
            var folder=copy?.Content??area.Source;
            row.Tool(L.S("Открыть папку"),"folder",545,12,45,46,()=>Reveal(folder)).ToolTip=folder;
            if(copy!=null){
                row.Tool(L.S("Проверить"),"check",594,12,43,46,()=>{
                    if(!preview)Feature(j=>AsaWorlds.Verify(copy,j),()=>Info(L.S("Готово"),L.S("Копия прошла проверку."),ReloadHere));
                });
                row.Action(L.S("Восстановить"),649,13,195,45,()=>Question(L.S("Восстановить"),
                    area.Title+"    ·    "+Date(copy.Time)+"\n\n"+L.S("Будет восстановлена вся выбранная папка, включая все миры внутри неё. Текущее содержимое останется отдельной копией. Закрой игру и сервер."),
                    L.S("Восстановить"),()=>{
                        if(!preview)Feature(j=>AsaWorlds.Restore(copy,j),()=>Info(L.S("Готово"),L.S("Сохранения восстановлены."),()=>AsaSaves(list,server)));
                    },()=>Paint(page)),"undo");
            }else row.Action(L.S("Создать копию"),633,13,210,45,()=>Copy(area),"save");
        }
        c.Pager(page,count,4,715,141,Paint);
        c.Para(shelf.Invalid>0?L.F($"Не удалось прочитать копий — {shelf.Invalid}. Они оставлены без изменений."):
            L.S("Копии хранятся на том же диске вне папки игры. Конфигурация, пароли и моды в них не входят."),31,526,849,60,15,shelf.Invalid>0?Gold:Sub);
        c.Action(L.S("Назад"),30,606,172,51,history?()=>AsaSaveView(list,server,shelf,false):Back,"back");
        if(history)c.Action(L.S("Текущие сохранения"),548,606,342,51,()=>AsaSaveView(list,server,shelf,false),"save",true);
        else{
            var all=c.Action(L.S("Скопировать всё"),548,606,342,51,()=>Copy(shelf.Live.Select(x=>x.Area).ToArray()),"copy",true);
            all.IsEnabled=count>0;all.Opacity=count>0?1:.45;
        }
    }
}
