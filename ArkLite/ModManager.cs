using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed partial class Launcher
{
    ModState[] modList=[];
    readonly Dictionary<ulong,PublicMod> descriptions=[];
    bool modsRead;
    ModDraft? currentMods;
    string? draftRoot;
    ModShelf modShelf=ModShelf.Empty;
    ModView modFilter;
    string modWords="";
    int lastModPage;
    const int ModPageSize=6;
    ModDraft Draft=>currentMods??=new(ModSide.Server,hostPlan?.Info.Mods??[]);
    ulong[] Wanted=>Draft.Items;

    string ModTitle(ulong id)=>descriptions.TryGetValue(id,out var pub)&&pub.Found&&!string.IsNullOrWhiteSpace(pub.Title)?pub.Title:
        modList.FirstOrDefault(m=>m.Id==id)?.Title??"Workshop "+id;
    string ModStatus(ulong id,bool required)
    {
        var local=modList.FirstOrDefault(x=>x.Id==id);
        if(descriptions.TryGetValue(id,out var detail)){
            if(!detail.Found)return L.S("Нет описания");
            if(detail.App!=Catalog.App)return L.S("Другая игра");
            if(detail.Collection)return L.S("Коллекция");
            if(detail.Unsupported)return L.S("Не поддерживается");
            if(local?.Stamp>0&&detail.Updated>local.Stamp)return L.S("Есть обновление");
            if(required&&detail.Children.Except(Wanted).Any())return L.S("Есть зависимости");
        }
        if(local?.Ready==true)return L.S("Установлен");
        if(local?.GameBytes>0)return L.S("Установлен частично");
        return local?.CacheBytes>0?L.S("В кэше Steam"):required?L.S("Не установлен"):L.S("Нет файлов");
    }
    void EditMods()=>OpenMods(ModSide.Server);
    void ModsPage(bool invited=false)=>OpenMods(invited&&friend!=null?ModSide.Friend:GameRoot==null&&ServerRoot!=null?ModSide.Server:ModSide.Solo);
    void OpenMods(ModSide side)
    {
        if(side==ModSide.Server){
            if(ServerRoot==null){NeedGame();return;}
            LoadHost();
        }
        var root=side==ModSide.Server?ServerRoot:GameRoot;
        void Show(ulong[] ids)
        {
            // Returning from a Steam install prompt should keep a pending order for the same game.
            if(currentMods is {Dirty:true} old&&old.Side==side&&EqualRoot(root,draftRoot)&&old.Source.SequenceEqual(ids)){
                ModRows(lastModPage);return;
            }
            draftRoot=root;
            currentMods=new(side,ids);modWords="";modFilter=ModView.All;ModRows(0);
        }
        ulong[] Configured()=>side switch{
            ModSide.Friend=>friend?.Mods??[],
            ModSide.Server=>hostPlan?.Info.Mods??[],
            _=>preview?previewMods:root==null?[]:SoloMods.Read(root)
        };
        if(preview){Show(Configured());return;}
        if(modsRead&&EqualRoot(root,modScanRoot)&&Environment.TickCount64-lastModRead<10000){Show(Configured());return;}
        RefreshMods(root,()=>Show(Configured()));
    }
    string? modScanRoot;
    long lastModRead;
    void RefreshMods(string? root,Action after)
    {
        if(preview){after();return;}
        var libs=libraries.ToArray();
        ReadPanel(job=>{
            var data=Workshop.Scan(libs,root,job);
            return Task.FromResult<Action>(()=>{modList=data;modsRead=true;modScanRoot=root;lastModRead=Environment.TickCount64;after();});
        },true);
    }
    void SyncCurrentMods()=>SyncMods(Wanted,ReadMods,0,Draft.Side==ModSide.Server?ServerRoot:null);
    void ReadMods()=>RefreshMods(Draft.Side==ModSide.Server?ServerRoot:GameRoot,()=>ModRows(lastModPage));
    void BackToMods()=>ModRows(lastModPage);
    void ResetModFilter(){modWords="";modFilter=ModView.All;lastModPage=0;}
    void LeaveMods(Action next)
    {
        if(!Draft.Dirty){next();return;}
        Question(L.S("Отменить правки?"),L.S("Изменения порядка и состава не применены. Сохранённые наборы останутся."),L.S("Отменить правки"),()=>{currentMods=null;next();},BackToMods);
    }
    void ModError(Exception error,Action back)=>Info(L.S("Проверь моды"),Program.SafeError(error),back);
    void TryMod(Action change,Action back)
    {
        try{change();}
        catch(Exception e)when(e is InvalidDataException or IOException or UnauthorizedAccessException or Win32Exception or ArgumentException){ModError(e,back);}
    }
    void ModifyMod(ulong id,Action back)
    {
        TryMod(()=>{
            if(!Wanted.Contains(id)&&descriptions.TryGetValue(id,out var detail)&&detail.Found&&!detail.Acceptable)
                throw new InvalidDataException(L.S("Выбери обычный мод для ARK: Survival Evolved."));
            Draft.Toggle(id);back();
        },back);
    }
    void ModRows(int step)
    {
        var draft=Draft;bool readOnly=draft.Side==ModSide.Friend;
        var c=Dialog(L.S("Менеджер модов"),1000,732,()=>LeaveMods(Dismiss));
        if(readOnly){
            c.Icon("people",31,77,21,Mint);
            c.T(L.S("Набор друга")+"   ·   "+friend?.Name,65,76,392,17,Mint,600);
        }else{
            void Group(ModSide side,string label,int left,int width){
                bool active=side==draft.Side;
                var b=c.Hit(label,left,68,width,45,()=>{if(!active)LeaveMods(()=>OpenMods(side));},active?Deep:Card,active?Mint:Line);
                b.Face().T(label,8,11,width-16,15,active?Mint:Sub,600,TextAlignment.Center);
            }
            Group(ModSide.Solo,L.S("Одиночная игра"),30,191);
            Group(ModSide.Server,L.S("Моды сервера"),229,186);
        }
        c.Action(L.S("Мои наборы"),532,68,173,45,()=>ModSets(0),"folder");
        c.Action(L.S("Мастерская"),717,68,200,45,()=>ShopHome(),"search",true);
        c.Tool(L.S("Обновить"),"refresh",922,68,48,45,ReadMods);
        c.Rule(30,129,940);
        var search=c.Field("",modWords,30,146,362,100);
        string hint=L.S("Найти по названию или ID");
        AutomationProperties.SetName(search,hint);
        search.Padding=new Thickness(40,4,10,4);search.ToolTip=hint;
        var ghost=c.Panel(30,146,358,42);ghost.IsHitTestVisible=false;
        ghost.Icon("search",11,11,20,Muted);
        var mark=ghost.T(hint,41,10,303,14,Muted);
        mark.Visibility=modWords.Length==0?Visibility.Visible:Visibility.Collapsed;
        var area=c.Panel(30,201,940,435);
        var footer=c.Panel(30,646,940,65);
        var filters=c.Panel(404,146,566,42);
        void Paint(int pageIndex)
        {
            area.Children.Clear();footer.Children.Clear();filters.Children.Clear();
            var report=ModCheck.Compare(Wanted,modList,descriptions);
            var issues=draft.Visible(modList,descriptions,"",ModView.Attention).Length;
            void Filter(ModView filter,string caption,int x,int w){
                bool on=modFilter==filter;
                var face=filters.Hit(caption,x,0,w,42,()=>{modFilter=filter;Paint(0);},on?Wash:"Transparent",on?Line:null).Face();
                face.T(caption,6,10,w-12,14,on?Text:filter==ModView.Attention&&issues>0?Gold:Muted,on?650:500,TextAlignment.Center);
            }
            Filter(ModView.All,L.S("Все моды"),0,137);
            Filter(ModView.Active,L.S("В наборе")+"  "+Wanted.Length,143,183);
            Filter(ModView.Attention,L.S("Требуют внимания")+"  "+issues,332,234);
            var ids=draft.Visible(modList,descriptions,modWords,modFilter);
            lastModPage=Math.Clamp(pageIndex,0,Math.Max(0,(ids.Length-1)/ModPageSize));
            int rowIndex=0;
            foreach(ulong id in ids.Skip(lastModPage*ModPageSize).Take(ModPageSize)){
                int pos=Array.IndexOf(Wanted,id);bool on=pos>=0;
                int y=rowIndex++*61+2;
                var local=modList.FirstOrDefault(x=>x.Id==id);
                var row=area.Panel(0,y,940,56);
                row.Box(0,0,940,56,on?"#192C34":Card,11);
                if(on)row.Box(0,10,3,36,Mint,1);
                if(readOnly)row.Icon(on?"check":"minus",14,17,20,on?Mint:Muted);
                else{
                    var btn=row.Hit((on?L.S("Убрать из набора"):L.S("Добавить в набор"))+" · "+id,5,4,46,48,()=>ModifyMod(id,()=>Paint(lastModPage)));
                    btn.Face().Mark(13,14,on);btn.ToolTip=btn.Tag;
                }
                var info=row.Hit(L.S("Мод ")+id,52,0,776,56,()=>ModDetails(id)).Face();
                info.T(on?(pos+1).ToString("00"):"—",0,16,40,15,on?Mint:Muted,600,TextAlignment.Center);
                string title=ModTitle(id);
                info.T(title,56,6,350,16,Text,600).ToolTip=title;
                info.T(id.ToString(),56,30,333,12.5,Sub);
                string label=ModStatus(id,on);
                string color=label==L.S("Установлен")?Mint:local?.Ready==true||on?Gold:Sub;
                info.Dot(418,25,7,color);info.T(label,434,17,189,14,color,550);
                info.T(local?.Total>0?SizeText(local.Total):"—",635,17,120,14,Sub,500,TextAlignment.Right);
                if(on&&!readOnly&&Wanted.Length>1){
                    void Move(int next){
                        draft.Move(id,next);
                        int index=Array.IndexOf(draft.Visible(modList,descriptions,modWords,modFilter),id);
                        Paint(Math.Max(0,index/ModPageSize));
                    }
                    if(pos>0)row.Tool(L.S("Выше")+" · "+id,"up",838,5,46,46,()=>Move(pos-1));
                    if(pos<Wanted.Length-1)row.Tool(L.S("Ниже")+" · "+id,"expand",886,5,46,46,()=>Move(pos+1));
                }else row.Tool(L.S("Открыть мод")+" · "+id,"next",884,5,46,46,()=>ModDetails(id));
            }
            if(ids.Length==0){
                bool empty=modList.Length+Wanted.Length==0&&modWords.Length==0&&modFilter==ModView.All;
                area.Box(0,2,940,362,Card,14,Line);
                area.Box(438,55,64,64,Deep,20);
                area.Icon(empty?"package":modFilter==ModView.Attention?"check":"search",453,70,34,Mint);
                area.T(empty?L.S("Добавь первый мод"):modWords.Length>0?L.S("Ничего не найдено"):
                    modFilter==ModView.Attention?L.S("Нет замечаний"):L.S("В наборе пока пусто"),50,143,840,23,Text,650,TextAlignment.Center);
                area.T(empty?L.S("Найди моды в Мастерской или вставь список друга."):L.S("Можно изменить фильтр или поискать в Мастерской."),50,192,840,15,Sub,400,TextAlignment.Center);
                area.Action(L.S("Поиск в Мастерской"),339,243,262,49,()=>ShopHome(modWords),"search",false,false,Mint);
            }
            area.Rule(0,375,940);
            if(draft.CanUndo)area.Tool(L.S("Отменить действие"),"undo",0,388,47,40,()=>{draft.Undo();Paint(lastModPage);});
            string summary=draft.Dirty?L.S("Есть изменения")+"   ·   +"+draft.Added.Length+"   −"+draft.Removed.Length:
                L.S("На диске")+"  "+SizeText(modList.Sum(m=>m.Total));
            if(report.Absent.Length>0)summary+="    ·    "+L.F($"Не хватает {report.Absent.Length}");
            area.T(summary,draft.CanUndo?55:3,396,695,15,draft.Dirty?Gold:Sub,550);
            area.Pager(lastModPage,ids.Length,ModPageSize,770,389,Paint);
            if(!readOnly)footer.Action(L.S("Добавить по ссылке"),0,7,215,52,()=>ImportMods(),"add");
            else footer.Action(L.S("Скопировать список"),0,7,215,52,()=>CopyIds(Wanted,BackToMods),"copy");
            if(Wanted.Length+modList.Length!=0)
                footer.Action(L.S("Сверить со Steam"),225,7,215,52,()=>LookupMods(Wanted.Concat(ids.Skip(lastModPage*ModPageSize).Take(ModPageSize)).Concat(modList.Select(m=>m.Id)).Distinct().ToArray(),BackToMods),"refresh",false,true,Mint);
            if(report.Absent.Length>0)footer.Action(L.S("Установить недостающие"),450,7,244,52,SyncCurrentMods,"download",false,false,Gold,14);
            if(draft.Dirty)footer.Action(L.S("Применить"),704,7,236,52,ReviewMods,"check",true);
            else if(Wanted.Length>0)footer.Action(L.S("Сохранить набор"),704,7,236,52,()=>SaveModSet(),"save");
            else footer.Action(L.S("Готово"),704,7,236,52,Dismiss,"check");
        }
        search.TextChanged+=(_,_)=>{modWords=search.Text;mark.Visibility=modWords.Length==0?Visibility.Visible:Visibility.Collapsed;Paint(0);};
        search.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;if(Draft.Visible(modList,descriptions,modWords,modFilter).Length==0)ShopHome(modWords);}};
        Paint(step);
    }
}
