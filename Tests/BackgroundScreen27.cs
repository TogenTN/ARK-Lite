using ArkLite;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

internal static partial class Program
{
    static void BackgroundScreen27(Launcher ui,Func<string,bool> contains)
    {
        const BindingFlags scope=BindingFlags.NonPublic|BindingFlags.Instance;
        var preview=typeof(Launcher).GetField("preview",scope)!;
        var read=typeof(Launcher).GetMethod("ReadPanel",scope)!;
        // Run the normal dispatcher loop without showing a window or talking to Steam.
        void RunUntil(Func<bool> result){
            var limit=Stopwatch.StartNew();
            var frame=new DispatcherFrame();
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(10)};
            timer.Tick+=(_,_)=>{if(result()||limit.ElapsedMilliseconds>10000)frame.Continue=false;};
            timer.Start();
            try{Dispatcher.PushFrame(frame);}finally{timer.Stop();}
            Assert(result(),"timely panel completion");
        }
        ui.Example(34);
        var canvas=new Canvas{Width=980,Height=230};
        using(var effect=new AmbientMotion(canvas)){
            var layer=(Canvas)canvas.Children[0];
            Assert(layer.Children.Count==21&&layer.Children.Cast<UIElement>().All(p=>p.RenderTransform is TranslateTransform t&&t.HasAnimatedProperties),"shared decorative animations");
            effect.Enable(false);effect.Enable(false);effect.Enable(true);
            effect.Enable(false);
        }
        int finished=0;
        void Start(Func<Job,Task<Action>> work){
            // Disable only the preview dispatch guard, with a local test delegate.
            // Construction, storage and dialogs continue in preview mode.
            preview.SetValue(ui,false);
            var prior=SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(ui.Dispatcher));
            try{read.Invoke(ui,[work,false]);}
            finally{SynchronizationContext.SetSynchronizationContext(prior);preview.SetValue(ui,true);}
        }
        Start(_=>Task.FromResult<Action>(()=>finished++));
        RunUntil(()=>finished==1);
        Assert(ui.Page.IsEnabled&&!contains("Ход операции"),"quick panel no lingering loader");
        var release=new TaskCompletionSource<Action>(TaskCreationOptions.RunContinuationsAsynchronously);
        Start(job=>{
            job.Report(new("Каталог","Длительная проверка",2,5),true);
            return release.Task;
        });
        RunUntil(()=>contains("Длительная проверка"));
        Assert(ui.Page.IsEnabled&&contains("Остановить"),"slow read can be stopped");
        release.SetResult(()=>{finished++;ui.Example(34);});
        RunUntil(()=>finished==2);
        Assert(ui.Page.IsEnabled&&!contains("Длительная проверка"),"slow operation returns to the menu");
    }
}
