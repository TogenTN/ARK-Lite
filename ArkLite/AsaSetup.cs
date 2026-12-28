using System.Windows;
using static ArkLite.Ui;

namespace ArkLite;

internal sealed partial class Launcher
{
    void AsaSetup(AsaList? existing=null,Library? target=null,HashSet<uint>? chosen=null)
    {
        void Back(){if(existing!=null)AsaHome(existing);else Dismiss();}
        var drivesForGame=preview?new List<Library>{new(@"D:\Steam"),new(@"F:\SteamLibrary")}:
            SteamFiles.Libraries(SteamFiles.Root());
        var candidates=SteamFiles.InstallOrder(drivesForGame.Select(l=>l.For(AsaInstall.Id)),l=>preview?0:l.Free);
        if(target!=null&&!candidates.Contains(target))target=null;
        target??=candidates.FirstOrDefault(l=>!preview&&File.Exists(l.Recipe))??candidates.FirstOrDefault();
        var old=target!=null&&!preview?TransferRecord.Existing(target):null;
        if(old!=null){
            var from=AsaCatalog.Pick(old.Depots);from.Validate();
            if(old.Branch!="public"||old.Mode!=PackMode.Fast.Algo())throw new InvalidDataException(L.S("Журнал загрузки повреждён."));
            chosen=old.Depots.ToHashSet();
        }
        chosen??=[AsaInstall.Base];
        var pick=chosen;
        var selected=AsaCatalog.Pick(pick);selected.Validate();
        void Render()=>AsaSetup(existing,target,pick);
        var c=Dialog("ARK: Survival Ascended  ·  "+L.S("Новая установка"),938,706,Back);
        c.Para(L.S("The Island уже включён. Выбери дополнительные карты. Лаунчер проверит права на игру и DLC через Steam."),30,67,867,52,15);
        int i=0;
        foreach(var map in AsaCatalog.Packs.Where(p=>p.Dlc!=0)){
            AsaMapButton(c,map.Title,map.Size(Branch.Public),i++,pick.Contains(map.Depot),()=>{
                if(old!=null){Info(L.S("Здесь уже начата загрузка"),L.S("Чтобы сохранить загруженные данные, продолжи с прежними параметрами. Для отдельной установки выбери другую библиотеку."),Render);return;}
                if(!pick.Add(map.Depot))pick.Remove(map.Depot);
                Render();
            },true);
        }
        var card=c.Sheet(30,424,878,91);
        AsaMetric(card,19,394,L.S("Ориентир без сжатия"),"≈ "+Catalog.SimpleSize(selected.Raw),Text);
        string free=target==null?L.S("Нет библиотеки"):target.Short+"  ·  "+Catalog.SimpleSize(preview?620_000_000_000:target.Free)+" "+L.S("свободно");
        var drives=card.Action(free,424,19,434,53,()=>{
            void Choose(int page){
                var chooser=Dialog(L.S("Выбери диск"),687,590,Render);
                int index=0;
                foreach(var library in candidates.Skip(page*5).Take(5)){
                    var f=chooser.Hit(library.Root,30,83+index++*72,626,63,()=>AsaSetup(existing,library,pick),library==target?Deep:Card,library==target?Mint:Line).Face();
                    f.Mark(20,20,library==target,true);
                    f.T(library.Root,55,17,347,16,Text,600);
                    f.T(Catalog.SimpleSize(preview?620_000_000_000:library.Free)+" "+L.S("свободно"),404,19,202,14,Sub,500,TextAlignment.Right);
                }
                if(candidates.Length==0)chooser.Para(L.S("Сначала добавь диск в Steam → Настройки → Хранилище."),31,110,606,116);
                chooser.Pager(page,candidates.Length,5,258,454,Choose);
                chooser.Action(L.S("Назад"),30,511,183,49,Render,"back");
                chooser.Action(L.S("Открыть хранилище"),228,511,242,49,()=>{if(!preview)SteamFiles.Open("steam://settings/storage");},"external");
                chooser.Action(L.S("Обновить"),485,511,171,49,()=>AsaSetup(existing,null,pick),"refresh");
            }
            Choose(0);
        },"disk");
        drives.ToolTip=target?.Root;
        c.Para(existing!=null?L.S("Ascended уже установлена. Повторная загрузка заблокирована. Для этой копии открой «Сжатие и восстановление»."):
            L.S("Скачивание из Steam по QR-коду. Готовые файлы сжимаются сразу, в крупных пакетах пропускаются пустые участки. Можно остановить и продолжить."),31,536,867,69,15,existing!=null?Gold:Sub);
        c.Action(L.S("Назад"),30,623,166,53,Back,"back");
        c.Action(L.S("Открыть в Steam"),211,623,247,53,()=>{if(!preview)OpenSteamAsa();},"external");
        if(existing!=null)c.Action(L.S("Сжатие и восстановление"),474,623,434,53,()=>AsaPacking(existing),"disk",true);
        else c.Action(old!=null?L.S("Продолжить загрузку"):L.S("Скачивать и сразу сжимать"),474,623,434,53,()=>{
            if(target==null){Info(L.S("Нет библиотеки"),L.S("Сначала добавь диск в Steam → Настройки → Хранилище."),Render);return;}
            ConfirmAsaDownload(target,selected,old!=null,Render);
        },"qr",true,fs:16);
    }
    void ConfirmAsaDownload(Library target,Selection selected,bool resume,Action back)
    {
        var c=Dialog(L.S("Скачивание со сжатием"),758,593,back);
        c.T("Ascended   ·   "+target.Root,31,74,693,18,Mint,600);
        c.Para(L.S("1. Выйди из клиента на ПК через Steam → Выход. Оставь мобильное приложение Steam открытым."),31,122,689,68);
        c.Para(L.S("2. Подтверди вход в ARK Lite через Steam Guard. Проверь имя устройства и регион. Никому не пересылай QR-код."),31,201,688,70);
        c.Para(L.S("3. После установки открой Steam на том же аккаунте. Для проверки, общих компонентов и обновлений может понадобиться ещё место."),31,287,690,82);
        bool low=!preview&&!resume&&target.Free<selected.Raw+Storage.Reserve;
        c.Para(low?L.S("Места меньше размера игры без сжатия. Загрузка может остановиться. Освободи место и продолжи в той же библиотеке."):
            L.S("Бета для новой установки. Экономия зависит от файлов. После проверки лаунчер добавит игру в библиотеку Steam."),31,386,689,98,15,Gold);
        c.Action(L.S("Назад"),31,511,237,51,back,"back");
        c.Action(L.S("Продолжить с QR-кодом"),285,511,443,51,()=>{
            if(preview||Busy())return;
            try{
                selected.Validate();SteamFiles.EnsureFresh(target);
                if(!target.IsAsa)throw new InvalidDataException(L.S("Состав пакетов Steam изменился."));
                RunStaged(target,selected,Safety.For(quiet));
            }catch(Exception e){Info(L.S("Подготовка к загрузке"),Program.SafeError(e),back,L.S("Вернуться"));}
        },"qr",true);
    }
}
