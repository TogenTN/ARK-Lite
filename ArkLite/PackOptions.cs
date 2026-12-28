using System.Windows;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed partial class Launcher
{
    int interruptedFloor;
    void ShowPackOptions(Scan complete,int? initialFloor=null)
    {
        var fullMode=mode;
        var size=complete.Remaining(fullMode);
        var selections=new[]{2,8,32}.Select(n=>complete.LargeOnly(n)).ToArray();
        bool CanRun(Scan option)=>option.Remaining(PackMode.Fast)>0;
        bool available=CanRun(selections[0]);
        int last=initialFloor??(packTarget==Target(complete.Install)?interruptedFloor:0);
        int limit=ExpressScope.Valid(last)?last:ExpressScope.Default;
        bool express=ExpressScope.Valid(last);
        var c=Dialog(L.S("Сжатие ARK"),724,584);
        c.T(complete.Install.Lib.Game,30,69,661,14,Sub);
        var panel=c.Panel(30,111,664,457);
        void Paint(){
            panel.Children.Clear();
            Switch(panel,0,0,664,L.S("Полное сжатие"),L.S("Экспресс"),express,v=>{express=v;Paint();});
            var active=express?selections.Single(x=>x.MinimumMiB==limit):complete;
            PackMode chosen=express?PackMode.Fast:fullMode;
            bool resume=active.Processed(chosen)>0;
            long bytes=express?active.Remaining(chosen):size;
            int count=active.Files.Count(x=>!active.Handled(x,chosen));
            if(express){
                foreach(var item in selections){
                    int n=item.MinimumMiB;
                    int i=n==2?0:n==8?1:2;
                    bool selected=limit==n;
                    var floorLabel=n==2?L.S("Больше файлов"):n==8?L.S("Крупные файлы"):L.S("Самые крупные");
                    var button=panel.Hit(floorLabel,i*224,61,216,45,()=>{limit=n;Paint();},selected?Deep:Card,selected?Mint:Line);
                    button.ToolTip=L.F($"От {n} МиБ");
                    button.Face().T(floorLabel,5,11,206,15,selected?Mint:Text,600,TextAlignment.Center);
                }
            }else{
                panel.Icon("balance",5,72,24,Mint);
                panel.T(chosen.Label(),40,69,612,19,Text,600).ToolTip=chosen.Algo();
            }
            panel.Box(0,123,664,90,Card,12,Line);
            panel.T(L.S("К обработке"),18,133,292,14,Sub);
            panel.T(Catalog.SimpleSize(bytes),17,157,299,24,Mint,650);
            panel.Box(325,137,1,61,Line,0);
            panel.T(L.S("Файлов"),349,133,292,14,Sub);
            panel.T(count.ToString("N0",L.Culture),348,157,297,24,Text,650);
            string note=express?bytes==0?L.S("Таких файлов не осталось. Выбери больше файлов или полное сжатие."):
                L.F($"Пропустим небольшие файлы — {active.DeferredCount:N0} ({Catalog.SimpleSize(active.Deferred)}). Позже их можно сжать в полном режиме."):
                L.S("Уже сжатые файлы останутся как есть. Для экономии времени выбери «Экспресс», чтобы обработать только крупные файлы.");
            if(!express&&resume)note=L.F($"Уже обработано {Catalog.SimpleSize(active.Processed(chosen))}. Текущий режим будет применён только к оставшимся файлам.");
            if(!express&&!available)note=L.S("Остались небольшие файлы. Уже сжатые файлы останутся без изменений.");
            panel.Para(note,2,227,658,78,16,express&&bytes==0?Gold:Text);
            panel.Para(L.S("Закрой игру и сервер. Дождись конца обновлений Steam. Сохранения, настройки и исполняемые файлы не обрабатываются."),2,313,659,68,15,Sub);
            panel.Action(L.S("Назад"),0,389,187,51,Dismiss,"back");
            string label=express?L.S("Запустить экспресс"):resume?L.S("Продолжить сжатие"):L.S("Начать сжатие");
            var start=panel.Action(label,221,389,443,51,()=>{
                if(bytes==0||Busy()||preview)return;
                BeginPack(active,chosen,false);
            },"fast",true);
            if(bytes==0){start.IsEnabled=false;start.Opacity=.4;}
        }
        Paint();
    }
    void BeginPack(Scan selection,PackMode chosen,bool restore)
    {
        if(Busy()||preview)return;
        var policy=Safety.For(quiet);
        if(restore)auto=false;
        TrackPack(selection.Install,restore,selection.MinimumMiB);
        RunOperation(async job=>{
            var result=await Maintenance.ChangeAsync(selection,chosen,restore,job,policy);
            return ()=>Finished(result,restore,selection.Install,selection.IsExpress?selection:null);
        },kind:restore?Operation.Restore:Operation.Compress);
    }
}
