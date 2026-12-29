using System.Windows;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed partial class Launcher
{
    int interruptedFloor;
    void ShowPackOptions(Scan complete,int? initialFloor=null,long? newGoal=null)
    {
        var fullMode=mode;
        var size=complete.Remaining(fullMode);
        var selections=new[]{2,8,32}.Select(n=>complete.LargeOnly(n)).ToArray();
        bool CanRun(Scan option)=>option.Remaining(PackMode.Fast)>0;
        bool available=CanRun(selections[0]);
        int last=initialFloor??(packTarget==Target(complete.Install)?interruptedFloor:0);
        int limit=ExpressScope.Valid(last)?last:ExpressScope.Default;
        bool express=ExpressScope.Valid(last);
        SpaceGoal? prior=newGoal==null&&packTarget==Target(complete.Install)?savedGoal:null;
        var desired=newGoal is >0?DiskRoom.Goal(newGoal.Value):prior==null?"":(prior.Requested/1_000_000_000m).ToString("0.#########",L.Culture);
        var c=Dialog(L.S("Сжатие ARK"),724,682);
        c.T(complete.Install.Lib.Game,30,69,661,14,Sub);
        var panel=c.Panel(30,111,664,555);
        void Paint(){
            panel.Children.Clear();
            Switch(panel,0,0,664,L.S("Полное сжатие"),L.S("Экспресс"),express,v=>{express=v;Paint();});
            var active=express?selections.Single(x=>x.MinimumMiB==limit):complete;
            PackMode chosen=express?PackMode.Fast:fullMode;
            bool resume=active.Processed(chosen)>0;
            long bytes=express?active.Remaining(chosen):size;
            int count=active.Files.Count-active.HandledCount(chosen);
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
            panel.T(L.S("К обработке"),18,136,175,14,Sub);
            panel.T(Catalog.SimpleSize(bytes),17,159,180,21,Text,650);
            panel.Box(197,139,1,57,Line,0);
            panel.T(L.S("Файлов"),217,136,136,14,Sub);
            panel.T(count.ToString("N0",L.Culture),216,159,133,21,Text,650);
            panel.Box(360,139,1,57,Line,0);
            var estimateTitle=panel.T(L.S("Примерное время"),380,136,268,14,Sub);
            var time=panel.T("—",379,159,270,20,Mint,650);
            string note=express?bytes==0?L.S("Таких файлов не осталось. Выбери больше файлов или полное сжатие."):
                L.F($"Пропустим небольшие файлы — {active.DeferredCount:N0} ({Catalog.SimpleSize(active.Deferred)}). Позже их можно сжать в полном режиме."):
                L.S("Уже сжатые файлы останутся как есть. Для экономии времени выбери «Экспресс», чтобы обработать только крупные файлы.");
            if(!express&&resume)note=L.F($"Уже обработано {Catalog.SimpleSize(active.Processed(chosen))}. Текущий режим будет применён только к оставшимся файлам.");
            if(!express&&!available)note=L.S("Остались небольшие файлы. Уже сжатые файлы останутся без изменений.");
            panel.Para(note,2,227,658,58,15,express&&bytes==0?Gold:Sub);
            var field=panel.Field(L.S("Освободить ещё, ГБ"),desired,2,291,213,10);
            var prediction=panel.T("",241,294,418,16,Mint,600);
            var hint=panel.T("",241,319,418,14,Sub,400,TextAlignment.Left,46,true);
            panel.Rule(0,378,664);
            panel.Para(L.S("Закрой игру и сервер. Дождись конца обновлений Steam. Сохранения, настройки и исполняемые файлы не обрабатываются."),2,396,659,64,15,Sub);
            panel.Action(L.S("Назад"),0,480,187,51,Dismiss,"back");
            string label=express?L.S("Запустить экспресс"):resume?L.S("Продолжить сжатие"):L.S("Начать сжатие");
            SpaceGoal? goal=null;
            var start=panel.Action(label,221,480,443,51,()=>{
                if(bytes<=0||Busy()||preview)return;
                BeginPack(active,chosen,false,goal);
            },"fast",true);
            long baseline=active.Saved;
            void RefreshGoal()
            {
                desired=field.Text;
                long? amount=SpaceGoal.Parse(desired);
                bool continuing=prior!=null&&prior.Requested==amount&&prior.Mode==chosen&&prior.Floor==active.MinimumMiB;
                goal=amount is >0 ? continuing?prior:new(amount.Value,baseline,chosen,active.MinimumMiB) : null;
                long credit=goal==null?0:Math.Clamp(baseline-goal.Baseline,0,goal.Requested);
                long? remaining=amount-credit;
                var f=Forecast.Estimate(active,chosen,quiet,readingSpeed,bytes,count,remaining,active.Drive);
                time.Text=f.Range();
                estimateTitle.Text=f.Observed?L.S("По прошлому замеру"):L.S("Примерное время");
                prediction.Text=L.F($"Можно освободить около {Catalog.SimpleSize(f.Saved)}");
                bool valid=amount==null||amount>0&&remaining>0&&remaining<=bytes;
                hint.Foreground=B(!valid||remaining>f.Saved?Gold:Sub);
                hint.Text=amount==null?L.S("Оставь пустым, чтобы обработать все выбранные файлы."):
                    amount<0?L.S("Введи объём от 0,001 ГБ."):
                    remaining==0?L.S("Цель достигнута"):
                    remaining>bytes?L.S("Уменьши цель или выбери больше файлов."):
                    credit>0?L.F($"Уже освобождено {Catalog.SimpleSize(credit)}. Осталось {Catalog.SimpleSize(remaining!.Value)}."):
                    remaining>f.Saved?L.S("Места может не хватить. Остановлюсь, когда закончатся файлы."):
                    L.S("Остановлюсь после файла, который закроет цель.");
                start.IsEnabled=bytes>0&&valid;
                start.Opacity=start.IsEnabled?1:.4;
            }
            field.TextChanged+=(_,_)=>RefreshGoal();RefreshGoal();
        }
        Paint();
    }
    void BeginPack(Scan selection,PackMode chosen,bool restore,SpaceGoal? goal=null)
    {
        if(Busy()||preview)return;
        var policy=Safety.For(quiet);
        if(restore)auto=false;
        TrackPack(selection.Install,restore,selection.MinimumMiB,goal);
        bool gentle=quiet;
        RunOperation(async job=>{
            var result=await Maintenance.ChangeAsync(selection,chosen,restore,job,policy,goal);
            var sample=new PackReading(selection.Install.Lib.Short,chosen,selection.MinimumMiB,gentle,
                result.AttemptedBytes,result.Saved,job.ActiveSeconds,result.AttemptedCount);
            return ()=>{
                if(!restore && result.Skipped==0 && sample.Fits(selection,chosen,gentle))readingSpeed=sample;
                Finished(result,restore,selection.Install,selection.IsExpress?selection:null);
            };
        },kind:restore?Operation.Restore:Operation.Compress);
    }
}
