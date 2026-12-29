using System.Windows;
using System.Windows.Controls;
using static ArkLite.Ui;
namespace ArkLite;
internal sealed partial class Launcher
{
    static AsaModScan DemoAsaMods()=>new([
        new(100002,70001,"Island Structures",238000000,false,true),new(100003,70002,"Map Markers",12000000,false,true),
        new(100004,70003,"Natural Colors",37000000,true,true),new(100005,70004,"Ocean Creatures",1734000000,false,true),
        new(100006,70005,"Tribe Storage",41000000,false,true),new(100007,70006,"Weather",83000000,false,true)],0,0);
    void AsaMods(AsaList list,AsaProfile? profile=null,Action<AsaProfile>? accept=null,Action? back=null,bool selected=false)
    {
        profile??=preview?AsaProfile.Initial with{Mods=[100003,100002]}:AsaProfile.Load(list.Game);
        back??=()=>AsaHome(list);
        void Open(AsaModScan inventory)=>AsaModView(list,profile,inventory,new(profile.Mods),accept,back,selected);
        if(preview){Open(DemoAsaMods());return;}
        ReadPanel(job=>{
            var inventory=AsaModList.Read(list.Game,job.Token,quiet);
            return Task.FromResult<Action>(()=>Open(inventory));
        },false);
    }
    void AsaModImport(AsaModDraft draft,AsaModScan inventory,Action back,Action applied)
    {
        var modal=Dialog(L.S("Набор для сервера"),718,459,back);
        modal.Para(L.S("Вставь номера проектов CurseForge через запятую или строку -mods= из батника. Пустой список отключит моды при следующем запуске сервера."),31,81,653,87,16);
        var text=modal.Field("CurseForge ID",draft.List,30,181,658,3500,true);
        Button? copy=null;
        copy=modal.Action(L.S("Скопировать"),213,379,207,50,()=>NotifyCopy(text.Text,copy!),"copy");
        modal.Action(L.S("Назад"),30,379,169,50,back,"back");
        modal.Action(L.S("Применить"),434,379,254,50,modal.Validate(299,68,()=>{
            draft.Replace(text.Text,inventory);applied();
        }),"check",true);
    }
    void AsaModView(AsaList list,AsaProfile profile,AsaModScan inventory,AsaModDraft draft,Action<AsaProfile>? accept,Action back,bool selected)
    {
        var c=Dialog(L.S("Моды")+"   ·   Ascended",968,726,Cancel);
        void Cancel(){
            if(draft.Order.SequenceEqual(profile.Mods))back();
            else Question(L.S("Выйти без сохранения?"),L.S("Изменения в списке модов сервера не сохранятся."),L.S("Выйти"),back,()=>Render(selected));
        }
        void Render(bool only)=>AsaModView(list,profile,inventory,draft,accept,back,only);
        void EditIds()=>AsaModImport(draft,inventory,()=>Render(selected),()=>Render(true));
        var filter=c.Field("", "",31,76,304,100);
        var placeholder=c.T(L.S("Поиск по названию или ID"),46,86,274,15,Muted);
        placeholder.IsHitTestVisible=false;
        var tabs=c.Panel(349,76,588,44);
        var rows=c.Panel(30,138,908,400);
        var bar=c.Panel(30,546,908,43);
        var note=c.T("",31,596,902,14,Sub,400,TextAlignment.Left,54,true);
        void Browse(){
            if(preview)return;
            Process.Start(new ProcessStartInfo(AsaModList.Site){UseShellExecute=true})?.Dispose();
        }
        bool biggest=false;
        void Paint(int requested){
            rows.Children.Clear();tabs.Children.Clear();bar.Children.Clear();
            placeholder.Visibility=filter.Text.Length==0?Visibility.Visible:Visibility.Hidden;
            var filtered=draft.Filter(inventory,selected,filter.Text.Trim(),biggest);
            int page=Math.Clamp(requested,0,Math.Max(0,(filtered.Length-1)/5));
            tabs.Action(L.S("Установлено")+"  ·  "+inventory.Items.Length,0,0,187,42,()=>{selected=false;Paint(0);},"package",!selected);
            tabs.Action(L.S("Для сервера")+"  ·  "+draft.Order.Count,197,0,183,42,()=>{selected=true;Paint(0);},"rack",selected);
            tabs.Action(L.S("Список ID"),390,0,198,42,EditIds,"grid");
            int k=0;
            foreach(var item in filtered.Skip(page*5).Take(5)){
                int at=draft.Order.IndexOf(item.Project);
                bool on=at>=0;
                var row=rows.Hit(item.Name,0,k++*80,908,71,()=>{
                    if(!on&&item.Cosmetic){Info("CurseForge",L.S("Это косметический мод. Он устанавливается на клиенте."),()=>Render(selected));return;}
                    draft.Toggle(item.Project);Paint(page);
                },on?Deep:Card,on?Mint:Line).Face();
                row.Mark(16,25,on);
                row.T(item.Name,52,9,490,17,Text,600);
                string badge=item.Cosmetic?L.S("Косметика"):item.Version==0?L.S("Нет на этом ПК"):"CurseForge";
                row.T(badge+"    ·    "+item.Project,52,38,465,14,item.Version==0?Gold:Sub,500);
                row.T(item.Bytes>0?Catalog.SimpleSize(item.Bytes):"—",542,23,148,15,Mint,550,TextAlignment.Right);
                if(selected){
                    row.T((at+1).ToString(),717,23,43,16,Text,600,TextAlignment.Center);
                    int y=(k-1)*80+13;
                    if(at>0)rows.Tool(L.S("Вверх"),"up",780,y,50,44,()=>{draft.Move(item.Project,-1);Paint(page);});
                    if(at+1<draft.Order.Count)rows.Tool(L.S("Вниз"),"expand",838,y,50,44,()=>{draft.Move(item.Project,1);Paint(page);});
                }else row.T(on?L.S("В наборе"):item.Cosmetic?L.S("Косметика"):L.S("Добавить"),719,23,169,15,on?Mint:Sub,600,TextAlignment.Right);
            }
            if(filtered.Length==0)rows.Para(filter.Text.Length>0?L.S("Ничего не найдено"):selected?
                L.S("Выбери моды во вкладке «Установлено» или вставь список ID."):L.S("Установи моды в самой игре через меню Mods List."),39,150,831,102,17);
            if(!selected)bar.Action(biggest?L.S("По названию"):L.S("Сначала крупные"),0,0,204,40,()=>{biggest=!biggest;Paint(0);},"balance",false,true,Mint);
            else bar.T(L.S("Стрелками можно изменить порядок загрузки."),5,10,576,14,Sub);
            bar.Pager(page,filtered.Length,5,730,1,Paint);
            int missing=inventory.Missing(draft.Order);
            note.Foreground=B(selected&&missing>0?Gold:Sub);
            note.Text=selected&&missing>0?L.F($"На этом ПК не найдено модов из набора — {missing}. Проверь их в игре через Mods List."):
                inventory.Skipped+inventory.OldCopies>0?L.F($"Пропущено старых или неизвестных папок — {inventory.Skipped+inventory.OldCopies}. Файлы оставлены на диске."):
                L.S("Установка и удаление модов — в игре через Mods List. Здесь ты выбираешь моды для сервера. Он загрузит их при запуске.");
        }
        filter.TextChanged+=(_,_)=>Paint(0);Paint(0);
        c.Action(L.S("Назад"),30,652,142,48,Cancel,"back");
        c.Action("CurseForge",185,652,164,48,Browse,"external");
        c.Action(L.S("Играть"),363,652,183,48,()=>AsaPlay(list),"play");
        c.Action(L.S("Сохранить набор"),571,652,367,48,()=>{
            try{inventory.CheckServer(draft.Order);}
            catch(InvalidDataException ex){Info("CurseForge",ex.Message,()=>Render(true));return;}
            var updated=(profile with{Mods=draft.Order.ToArray()}).Checked();
            if(!preview)updated.Save(list.Game);
            if(accept!=null)accept(updated);
            else Info(L.S("Готово"),L.S("Набор сохранён. Он применится при запуске сервера через ARK Lite."),back);
        },"check",true);
    }
}
