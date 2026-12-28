using System.Windows;
using static ArkLite.Ui;
namespace ArkLite;
internal sealed partial class Launcher
{
    List<OtherGame> other=[];
    int otherPage;
    PackMode otherMode=PackMode.Smart;
    void GameList()
    {
        if(preview){GameRows(0);return;}
        var libs=libraries.ToArray();
        Feature(j=>other=OtherGames.Find(libs),()=>GameRows(0));
    }
    void GameRows(int step)
    {
        otherPage=step;
        var c=Dialog("Steam Lite",876,688);
        c.T(L.S("Локальные игры и приложения на NTFS  ·  ")+other.Count,30,71,750,16,Sub);
        c.Para(L.S("Выбери одну игру для анализа. Сжатие обрабатывает только поддерживаемые форматы ресурсов. ARK и системные компоненты Steam исключены."),30,111,809,65);
        int n=0;
        foreach(var game in other.Skip(7*step).Take(7)){
            var cell=c.Hit(L.S("Игра ")+game.App,30,184+n*51,816,48,()=>ScanOther(game),n%2==0?Card:"Transparent").Face();
            cell.Icon("package",12,13,22,Mint);
            cell.T(game.Name,47,11,472,16,Text,600);
            cell.T(game.Library.Short,546,13,57,14,Sub);
            cell.T(Catalog.Space(game.Size),606,12,150,15,Sub,600,TextAlignment.Right);cell.Icon("next",778,14,20,Sub);n++;
        }
        if(other.Count==0)c.T(L.S("Нет подходящих установок на локальных дисках."),32,294,807,18,Sub,500,TextAlignment.Center);
        c.Pager(step,other.Count,7,670,550,GameRows);
        c.Action(L.S("Обновить"),30,605,195,51,GameList,"refresh");
        c.Action(L.S("Закрыть список"),623,605,223,51,Dismiss,"check",true);
    }
    void ScanOther(OtherGame game)
    {
        WorkTask(j=>{
            var data=OtherGames.Inspect(game,j);
            return Task.FromResult<Action>(()=>ShowOther(data));
        });
    }
    void ShowOther(AssetList data)
    {
        void Back()=>GameRows(otherPage);
        var c=Dialog(L.S("Ресурсы игры"),786,600,Back);
        c.T(data.App.Name,30,70,722,22,Text,650);
        c.T(data.App.Root,30,107,719,14,Sub);
        c.Box(30,155,726,106,Card,12,Line);
        string[] labels=[L.S("Можно обработать"),L.S("Уже сэкономлено"),L.S("Для отката")];
        string[] values=[SizeText(data.Bytes),SizeText(data.Saved),SizeText(data.Need)];
        for(int i=0;i<3;i++){
            c.T(labels[i],49+241*i,175,220,14,Sub);c.T(values[i],49+241*i,204,221,22,i==1?Mint:Text,650);
        }
        c.T(L.F($"Файлов в журнале  {data.Owned}    ·    Найдено ресурсов  {data.Files.Count}    ·    Пропущено  {data.Skipped}"),31,278,727,14,Sub);
        for(int i=0;i<4;i++){
            var m=Catalog.Modes[i];bool on=otherMode==m;
            var b=c.Hit(L.S("Режим ")+m.Label(),31+i*184,331,173,48,()=>{otherMode=m;ShowOther(data);},on?Deep:Card,on?Mint:Line).Face();
            b.T(m.Label(),1,12,169,15,on?Mint:Text,600,TextAlignment.Center);
        }
        c.Para(L.S("Закрой игру и выйди из Steam. Совместимость каждой игры и её античита нужно проверять отдельно. Не используй сжатие, если разработчик запрещает изменение способа хранения ресурсов."),31,403,716,93,14.5,Gold);
        void Change(bool restore){
            var m=otherMode;var policy=Safety.For(quiet);
            Question(restore?L.S("Распаковать ресурсы?"):L.S("Сжать ресурсы игры?"),data.App.Name+"\n"+(restore?L.S("Только файлы из журнала Steam Lite. Потребуется около ")+SizeText(data.Need)+L.S(" и запас."):
                L.S("Подходит для обработки ")+SizeText(data.Bytes)+L.S(". Режим «")+m.Label()+L.S("». Перед началом и после обработки будет сверяться содержимое каждого файла."))+L.S("\nИгра и Steam должны быть закрыты."),restore?L.S("Распаковать"):L.S("Начать сжатие"),()=>{
                RunOperation(j=>{
                    var result=OtherGames.Apply(data,m,restore,j,policy);
                    return Task.FromResult<Action>(()=>Info(L.S("Steam Lite · готово"),L.F($"Изменено файлов — {result.Changed}. Пропущено — {result.Skipped}. ")+(restore?L.S("Дополнительно занято "):L.S("Освобождено "))+SizeText(Math.Abs(result.Saved))+"."));
                },extra:true,kind:restore?Operation.UnpackingOther:Operation.PackingOther);
            },()=>ShowOther(data));
        }
        c.Action(L.S("Назад"),30,517,135,51,Back);
        if(data.Owned>0)c.Action(L.S("Снять сжатие"),184,517,240,51,()=>Change(true),"restore");
        if(data.Bytes>0)c.Action(L.S("Сжать ресурсы"),474,517,282,51,()=>Change(false),"max",true);
    }
}
