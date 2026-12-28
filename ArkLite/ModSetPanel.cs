using System.Windows;
using System.Windows.Controls;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed partial class Launcher
{
    void CopyIds(ulong[] ids,Action back)
    {
        if(!preview)Clipboard.SetText(string.Join(",",ids));
        Info(L.S("Скопировано"),L.S("Отправь список другу. Порядок модов сохраняется, адрес и пароли сервера в список не попадают."),back);
    }
    void ModSets(int page)
    {
        if(!preview)modShelf=ModShelf.Read(ModShelf.Location);
        int current=Math.Clamp(page,0,Math.Max(0,(modShelf.Sets.Length-1)/5));
        var c=Dialog(L.S("Мои наборы"),796,647,BackToMods);
        c.Para(L.S("Сохрани порядок модов для разных миров. При загрузке набора можно сначала проверить изменения."),31,72,734,59);
        void Again()=>ModSets(current);
        if(modShelf.Sets.Length==0){
            c.Box(30,151,736,282,Card,14,Line);
            c.Icon("folder",373,196,50,Mint);
            c.T(L.S("Нет сохранённых наборов"),51,279,692,21,Text,600,TextAlignment.Center);
            c.T(L.S("Собери список модов и дай ему название."),51,324,692,15,Sub,400,TextAlignment.Center);
        }
        int n=0;
        foreach(var preset in modShelf.Sets.Skip(current*5).Take(5)){
            var r=c.Sheet(30,137+n++*67,736,60);
            r.T(preset.Name,17,6,355,16,Text,600).ToolTip=preset.Name;
            int missing=preset.Ids.Except(modList.Where(i=>i.Ready).Select(i=>i.Id)).Count();
            r.T(L.S("Модов")+"  "+preset.Ids.Length+"   ·   "+L.F($"Не хватает {missing}"),17,31,355,13,missing>0?Gold:Sub);
            r.Tool(L.S("Скопировать список"),"copy",389,7,49,47,()=>CopyIds(preset.Ids,Again));
            r.Tool(L.S("Удалить набор"),"close",448,7,49,47,()=>Question(L.S("Удалить набор?"),
                preset.Name+"\n\n"+L.S("Файлы модов, подписки и применённый порядок сохранятся."),L.S("Удалить набор"),()=>{
                    KeepModSet(preset.Name,null);Again();
                },Again));
            if(Draft.Side!=ModSide.Friend)
                r.Action(L.S("Загрузить набор"),507,8,215,44,()=>ImportPreview(preset.Ids,Again),"folder",false,true,Mint);
        }
        c.Pager(current,modShelf.Sets.Length,5,596,476,ModSets);
        c.Rule(30,530,736);
        c.Action(L.S("Назад"),30,560,153,51,BackToMods,"back");
        if(Wanted.Length!=0){
            c.Action(L.S("Скопировать список"),197,560,245,51,()=>CopyIds(Wanted,Again),"copy",false,true,Mint);
            c.Action(L.S("Сохранить набор"),457,560,309,51,()=>SaveModSet(Again),"save",true);
        }
    }
    void KeepModSet(string name,ulong[]? ids)
    {
        if(!preview)modShelf=ModShelf.Read(ModShelf.Location);
        var next=modShelf.Change(name,ids);
        if(!preview)LocalStore.Save(ModShelf.Location,next);
        modShelf=next;
    }
    void SaveModSet(Action? previous=null,string name="")
    {
        var back=previous??BackToMods;
        var c=Dialog(L.S("Сохранить набор"),664,402,back);
        var field=c.Field(L.S("Название набора"),name,31,85,602,60);
        c.Para(L.S("Сохраняются только ID модов и порядок загрузки. Настройки мира не изменятся."),31,185,602,82,15,Sub);
        c.Action(L.S("Назад"),31,316,164,51,back,"back");
        c.Action(L.S("Сохранить"),326,316,307,51,c.Validate(174,108,()=>{
            string key=Verified.Label(field.Text);
            if(!preview)modShelf=ModShelf.Read(ModShelf.Location);
            void Save(){KeepModSet(key,Wanted);ModSets(0);}
            if(modShelf.Sets.Any(s=>s.Name.Equals(key,StringComparison.OrdinalIgnoreCase))){
                Question(L.S("Заменить набор?"),key+"\n\n"+L.S("Предыдущий список с этим названием будет заменён."),L.S("Заменить набор"),Save,()=>SaveModSet(back,key));
            }else Save();
        }),"save",true);
    }
    void ReviewMods()
    {
        var draft=Draft;
        if(!draft.Dirty||draft.Side==ModSide.Friend)return;
        bool solo=draft.Side==ModSide.Solo;
        var report=ModCheck.Compare(Wanted,modList,descriptions);
        if(report.Wrong.Length>0){
            Info(L.S("Проверь моды"),L.S("Выбери обычный мод для ARK: Survival Evolved.")+"\n"+string.Join(", ",report.Wrong.Take(5)),BackToMods);return;
        }
        if(solo&&report.Absent.Length>0){
            Info(L.S("Сначала установи недостающие моды в ARK."),L.S("Подписка открывается в Steam. После загрузки запусти ARK и дождись установки модов."),()=>SyncCurrentMods(),L.S("Показать список"));return;
        }
        string target=solo?L.S("Одиночная игра"):L.S("Моды сервера")+"  ·  "+hostPlan?.Info.Name;
        var c=Dialog(L.S("Применить набор?"),786,626,BackToMods);
        c.T(target,31,70,719,16,Mint,600);
        c.T(L.F($"Было {draft.Source.Length}   →   Станет {Wanted.Length}")+(draft.OrderChanged?"   ·   "+L.S("Изменится порядок"):""),31,120,716,19,Text,650);
        void LineOfMods(string title,ulong[] ids,int y,string color){
            c.T(title+"   "+ids.Length,31,y,216,15,color,600);
            string value=ids.Length==0?"—":string.Join(", ",ids.Take(4).Select(ModTitle))+(ids.Length>4?" …":"");
            c.T(value,258,y,495,15,Text,500).ToolTip=string.Join("\n",ids.Select(ModTitle));
        }
        LineOfMods(L.S("Включатся"),draft.Added,171,Mint);
        LineOfMods(L.S("Отключатся"),draft.Removed,207,Gold);
        c.Rule(31,250,724);
        c.Para(solo?L.S("Изменится порядок в настройках одиночной игры. Перед записью ARK Lite сделает копию файла настроек."):
            L.S("Сохранится только профиль лаунчера. Настройки сервера изменятся при следующем управляемом запуске."),31,272,718,75,16,Sub);
        var notes=new List<string>();
        if(draft.Removed.Length>0)notes.Add(L.S("Перед запуском сделай копию мира. Без модов их предметы и постройки могут исчезнуть."));
        if(report.Absent.Length>0)notes.Add(L.S("Перед запуском установи моды в папку сервера."));
        if(report.Needs.Length>0)notes.Add(L.F($"Не включены зависимости из Steam: {report.Needs.Length}"));
        if(report.Outdated.Length>0)notes.Add(L.S("Дождись обновления модов в Steam."));
        if(report.Unavailable.Length>0)notes.Add(L.S("Данные Steam доступны не для всех модов."));
        if(notes.Count>0){
            c.Box(31,359,724,142,"#312A22",10);
            c.Para(string.Join("\n",notes),47,369,690,123,14,Gold);
        }else c.Para(L.S("Проверки файлов не выявляют все конфликты между модами."),31,373,720,68,15,Sub);
        c.Action(L.S("Назад"),31,540,151,52,BackToMods,"back");
        c.Action(L.S("Сохранить набор"),194,540,238,52,()=>SaveModSet(ReviewMods),"save",false,true,Mint);
        c.Action(solo?L.S("Применить к игре"):L.S("Применить к серверу"),444,540,311,52,()=>TryMod(()=>{
            if(solo){
                if(installed==null){NeedGame();return;}
                if(!preview)SoloMods.Apply(installed,draft,libraries);else previewMods=Wanted.ToArray();
            }else{
                if(hostPlan==null||!hostPlan.Info.Mods.SequenceEqual(draft.Source)||!EqualRoot(configuredRoot,ServerRoot)){
                    Info(L.S("Состояние изменилось"),L.S("Открой менеджер модов заново."),BackToMods);return;
                }
                KeepHost(hostPlan with{Info=hostPlan.Info with{Mods=Wanted.ToArray()}});
            }
            currentMods=new(draft.Side,draft.Items);ResetModFilter();Draw();
            Info(solo?L.S("Моды применены"):L.S("Профиль сохранён"),
                solo?L.S("Проверь порядок модов в меню ARK до загрузки мира."):L.S("Список модов сохранён. Дождись установки всех модов перед запуском сервера."),BackToMods);
        },BackToMods),"check",true);
    }
}
