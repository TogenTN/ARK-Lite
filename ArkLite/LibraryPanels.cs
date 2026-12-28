using System.Windows;
using static ArkLite.Ui;
namespace ArkLite;
internal sealed partial class Launcher
{
    ModState[] modList=[];
    readonly Dictionary<ulong,PublicMod> descriptions=[];
    bool modsRead;
    bool useFriendMods;
    int lastModPage;
    void ModsPage(bool invited=false)
    {
        useFriendMods=invited&&friend!=null;
        if(!preview&&hostPlan==null&&ServerRoot!=null)LoadHost();
        if(preview||modsRead){ModRows(0);return;}
        ReadMods();
    }
    void ReadMods()
    {
        var libs=libraries.ToArray();var root=GameRoot;
        Feature(job=>{modList=Workshop.Scan(libs,root,job);modsRead=true;},()=>ModRows(0));
    }
    ulong[] Wanted=>useFriendMods?friend?.Mods??[]:hostPlan?.Info.Mods??[];
    string ModTitle(ulong id)=>descriptions.TryGetValue(id,out var pub)&&!string.IsNullOrWhiteSpace(pub.Title)?pub.Title:
        modList.FirstOrDefault(m=>m.Id==id)?.Title??"Workshop "+id;
    string ModStatus(ulong id,bool required)
    {
        var local=modList.FirstOrDefault(x=>x.Id==id);
        if(descriptions.TryGetValue(id,out var detail)){
            if(!detail.Found)return L.S("Нет описания");
            if(detail.App!=Catalog.App)return L.S("Другая игра");
            if(detail.Collection)return L.S("Коллекция");
            if(local?.Stamp>0&&detail.Updated>local.Stamp)return L.S("Есть обновление");
            if(detail.Children.Except(Wanted).Any())return L.S("Есть зависимости");
        }
        if(local?.Ready==true)return required?L.S("Установлен"):L.S("Вне профиля");
        return local?.CacheBytes>0?L.S("В кэше Steam"):required?L.S("Не установлен"):L.S("Нет файлов");
    }
    void ModRows(int step)
    {
        var target=Wanted;var ids=target.Concat(modList.Select(m=>m.Id)).Distinct().ToArray();
        lastModPage=step;
        var c=Dialog(L.S("Моды Steam"),946,698);
        if(target.Length>0)c.Action(L.S("Синхронизировать"),528,61,222,42,()=>SyncMods(target,()=>{if(!modsRead&&!preview)ReadMods();else ModRows(step);}),"download",false,true,Mint);
        c.T((useFriendMods?L.S("Набор друга"):L.S("Серверный профиль"))+"  ·  "+target.Length+L.S(" модов    /    На диске ")+SizeText(modList.Sum(m=>m.Total)),30,74,target.Length>0?483:700,15,Sub);
        c.Action(L.S("Обновить"),764,61,150,42,ReadMods,"refresh",false,true,Mint);
        var report=ModCheck.Compare(target,modList,descriptions);
        string status=target.Length==0?L.S("Моды в профиле не указаны. Можно добавить ID из Мастерской."):
            L.F($"Не хватает {report.Absent.Length}   ·   Связей вне набора {report.Needs.Length}   ·   Обновлений {report.Outdated.Length}   ·   Без данных Steam {report.Unavailable.Length}");
        c.Box(30,113,886,49,Deep,9);c.T(status,46,127,853,14,Mint,600);
        c.T(L.S("Мод и порядок"),39,181,350,13,Muted,600);
        c.T(L.S("Статус"),450,181,166,13,Muted,600);
        c.T(L.S("На диске"),681,181,145,13,Muted,600,TextAlignment.Right);
        int n=0;
        foreach(var id in ids.Skip(step*6).Take(6)){
            bool need=target.Contains(id);int pos=Array.IndexOf(target,id);
            var state=modList.FirstOrDefault(s=>s.Id==id);var label=ModStatus(id,need);
            double y=209+51*n++;
            var row=c.Hit(L.S("Мод ")+id,31,y,882,48,()=>ModDetails(id),n%2==1?Card:"Transparent").Face();
            row.T(need?(pos+1).ToString("00"):"—",10,13,37,14,need?Mint:Muted,600);
            row.T(ModTitle(id),52,5,347,15,Text,600);
            row.T(id.ToString(),52,26,330,12,Sub);
            row.T(label,420,13,206,14,label==L.S("Установлен")?Mint:label==L.S("Вне профиля")?Sub:Gold,600);
            row.T(state==null?"—":SizeText(state.Total),659,13,136,14,Text,600,TextAlignment.Right);
            row.Icon("next",846,14,19,Sub);
        }
        if(ids.Length==0){
            c.Icon("package",445,242,56,Mint);
            c.T(L.S("Здесь пока нет модов"),30,314,886,22,Text,650,TextAlignment.Center);
            c.T(L.S("Открой Мастерскую Steam или добавь набор из профиля."),30,360,886,15,Sub,400,TextAlignment.Center);
        }
        c.Pager(step,ids.Length,6,740,522,ModRows);
        c.T(L.S("Связи указывает автор. Конфликты кода не проверяются. После подписки дождись"),32,520,687,13,Muted);
        c.T(L.S("загрузки в Steam, открой игру для установки модов и нажми «Обновить»."),32,540,687,13,Muted);
        c.Rule(30,569,886);
        c.Action(L.S("Мастерская"),30,604,199,54,()=>{if(!preview)SteamFiles.Open("steam://openurl/https://steamcommunity.com/app/346110/workshop/");},"external");
        c.Action(L.S("Моды сервера"),243,604,202,54,()=>{if(ServerRoot==null){NeedGame();return;}LoadHost();EditMods();},"balance");
        if(installed!=null)c.Action(L.S("Запустить ARK"),459,604,163,54,LaunchGame,"play",false,true,Mint,14);
        if(ids.Length>0)c.Action(L.S("Сверить со Steam"),632,604,283,54,()=>LookupMods(ids.Skip(step*6).Take(6).Concat(target).Distinct().Take(200).ToArray(),()=>ModRows(step)),"refresh",true);
    }
    void LookupMods(ulong[] ids,Action back)
    {
        WorkTask(async j=>{
            j.Report(new(L.S("Сверяю моды с Мастерской"),L.S("Запрашиваю общедоступные данные по ID модов без входа в аккаунт.")),true);
            var result=await SteamSession.DescribeModsAsync(ids,j.Token);
            return ()=>{foreach(var d in result)descriptions[d.Key]=d.Value;back();};
        },false);
    }
    void ModDetails(ulong id)
    {
        var m=modList.FirstOrDefault(x=>x.Id==id);
        descriptions.TryGetValue(id,out var item);
        void Back()=>ModRows(lastModPage);
        var c=Dialog(ModTitle(id),756,553,Back);
        c.T("Steam ID "+id+"   ·   "+ModStatus(id,Wanted.Contains(id)),31,76,686,16,Mint,600);
        c.T(L.S("В игре"),31,131,326,15,Sub);c.T(m==null?"—":SizeText(m.GameBytes),31,161,313,24,Text,650);
        c.T(L.S("В Мастерской на диске"),380,131,323,15,Sub);c.T(m==null?"—":SizeText(m.CacheBytes),380,161,317,24,Text,650);
        c.Rule(31,217,690);
        c.T(L.S("Опубликованные связи"),31,239,680,17,Text,650);
        string details=item?.Found!=true?L.S("Нажми «Сверить со Steam», чтобы получить описание."):item.Children.Length==0?
            L.S("У Steam нет сведений о дополнительных связях. Проверь требования на странице мода."):string.Join(", ",item.Children.Take(24).Select(v=>v.ToString()));
        c.Para(details,31,276,685,96);
        if(item?.Children.Length>0&&hostPlan!=null&&!useFriendMods&&item.App==Catalog.App&&!item.Collection)
            c.Action(L.S("Добавить связи в набор сервера"),30,377,359,42,()=>EditMods(hostPlan.Info.Mods.Concat(item.Children).Distinct().ToArray()),"add",false,true,Mint);
        c.Action(L.S("Назад"),31,474,123,48,Back);
        c.Action(L.S("Сверить со Steam"),167,474,238,48,()=>LookupMods([id],()=>ModDetails(id)),"refresh");
        c.Action(L.S("Открыть мод"),419,474,305,48,()=>{if(!preview)SteamFiles.Open(Workshop.Uri(id));},"external",true);
    }
    void EditMods(ulong[]? values=null)
    {
        if(hostPlan==null){NeedGame();return;}
        var plan=hostPlan;
        var c=Dialog(L.S("Моды выделенного сервера"),748,503);
        c.Para(L.S("Укажи ID из адресов страниц Мастерской через запятую в порядке загрузки. Для сервера без модов оставь поле пустым."),31,77,682,78);
        var input=c.Field(L.S("Список модов"),string.Join(", ",values??plan.Info.Mods),31,168,685,4800,true);
        c.Para(L.S("Сохранение меняет только локальный профиль. При управляемом запуске ID будут записаны в ActiveMods. Проверь, что файлы модов есть и на сервере, и у игроков."),31,298,682,100,15,Gold);
        c.Action(L.S("Отмена"),31,420,173,51,Dismiss);
        c.Action(L.S("Сохранить набор"),421,420,294,51,c.Validate(298,94,()=>{
            var mods=Verified.Mods(input.Text);
            KeepHost(plan with{Info=plan.Info with{Mods=mods}});
            useFriendMods=false;modsRead=false;Draw();ModsPage();
        }),"check",true);
    }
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
