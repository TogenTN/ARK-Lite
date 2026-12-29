using ArkLite;
using System.Windows;
using System.Windows.Threading;

internal static partial class Program
{
    // Optional native desktop smoke test. No profile, single-instance event or Steam is involved.
    static void Tray28()
    {
        var app=ArkLite.Program.CreateApp();
        var window=new Window{ShowInTaskbar=false,ShowActivated=false,WindowStyle=WindowStyle.None,Opacity=0,
            WindowStartupLocation=WindowStartupLocation.Manual,Top=-12000,Left=-12000,Width=128,Height=80};
        Exception? problem=null;
        bool checkedHidden=false;
        using var icon=new AsaReminder(window,()=>{},()=>{});
        window.Loaded+=(_,_)=>{
            if(checkedHidden)return;
            checkedHidden=true;
            window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(async ()=>{
                try{
                    var bounds=StudioBounds.Area(window,Rect.Empty);
                    Assert(!bounds.IsEmpty&&bounds.Width>100&&bounds.Height>100,"physical work area");
                    Assert(icon.Pin()&&icon.Pinned,"shell accepted a real icon");
                    window.Hide();
                    await Task.Delay(125);
                    Assert(!window.IsVisible&&window.IsLoaded&&icon.Pin(),"hidden window keeps a live event source");
                    window.Show();
                    icon.Unpin();
                    Assert(window.IsVisible&&!icon.Pinned,"restore and unpin");
                    Assert(icon.Pin(),"repeat registration");
                    icon.Unpin();
                }catch(Exception e){problem=e;}
                finally{icon.Dispose();window.Close();}
            }));
        };
        app.Run(window);
        if(problem!=null)throw problem;
        Assert(checkedHidden,"desktop check ran");
        Console.WriteLine($"PASS {checks} native desktop checks");
    }
}
