using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed partial class Launcher
{
    const string WakeName=Program.Instance+"_activate";
    EventWaitHandle? wake;
    RegisteredWaitHandle? wait;
    internal static bool WakeExisting()
    {
        try{
            using var signal=EventWaitHandle.OpenExisting(WakeName);
            return signal.Set();
        }catch(Exception e)when(e is WaitHandleCannotBeOpenedException or UnauthorizedAccessException or IOException){return false;}
    }
    void ConnectDesktop()
    {
        if(preview)return;
        try{
            wake=new EventWaitHandle(false,EventResetMode.AutoReset,WakeName);
            wait=ThreadPool.RegisterWaitForSingleObject(wake,(_,_)=>{
                if(!Dispatcher.HasShutdownStarted)Dispatcher.InvokeAsync(RestoreLauncher);
            },null,Timeout.Infinite,false);
        }catch(Exception e)when(e is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException){}
        Closed+=(_,_)=>{wait?.Unregister(null);wake?.Dispose();toastTimer.Stop();};
        StateChanged+=(_,_)=>{
            if(WindowState!=WindowState.Minimized){
                if(asaReminder?.Pinned==true)asaReminder.Unpin();
                FitStudio();return;
            }
            if(!style.ToTray||exitAfter)return;
            Dispatcher.BeginInvoke(DispatcherPriority.Background,()=>{
                if(IsLoaded&&!asaClosed&&!exitAfter&&style.ToTray&&WindowState==WindowState.Minimized&&
                    asaReminder?.Pin()==true)Hide();
            });
        };
        toastTimer.Tick+=(_,_)=>RemoveToast();
        PreviewMouseMove+=(_,e)=>{
            if(!Fx&&lastButton==null)return;
            Button? hovering=null;
            for(var node=e.OriginalSource as DependencyObject;node is Visual&&node!=this;node=VisualTreeHelper.GetParent(node))
                if(node is Button match){hovering=match;break;}
            if(hovering==lastButton)return;
            if(lastButton!=null)ButtonMotion(lastButton,false);
            lastButton=hovering;
            if(hovering!=null&&Fx)ButtonMotion(hovering,true);
        };
        MouseLeave+=(_,_)=>EndHover();
    }
    void EndHover()
    {
        if(lastButton!=null)ButtonMotion(lastButton,false);
        lastButton=null;
    }
    void RestoreLauncher()
    {
        if(asaClosed||exitAfter||preview)return;
        if(!IsVisible)Show();
        if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
        asaReminder?.Unpin();
        Activate();Focus();
    }
    void TrayMenu()
    {
        var menu=new ContextMenu{Placement=PlacementMode.MousePoint,StaysOpen=false};
        var open=new MenuItem{Header=L.S("Открыть ARK Lite")};
        open.Click+=(_,_)=>RestoreLauncher();
        var quit=new MenuItem{Header=L.S("Выйти из ARK Lite")};
        quit.Click+=(_,_)=>{RestoreLauncher();Close();};
        menu.Items.Add(open);menu.Items.Add(new Separator());menu.Items.Add(quit);
        menu.IsOpen=true;
    }
    readonly DispatcherTimer toastTimer=new(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(5)};
    Canvas? toast;
    void RemoveToast()
    {
        toastTimer.Stop();
        if(toast!=null)Page.Children.Remove(toast);
        toast=null;
    }
    void Announce(string title,string message)
    {
        if(asaClosed||exitAfter||preview)return;
        if(!IsActive||WindowState==WindowState.Minimized||!IsVisible){
            asaReminder?.Post(title,message);return;
        }
        if(modal.Visibility==Visibility.Visible)return;
        RemoveToast();
        var card=toast=Page.Panel(W-460,68,435,83);
        card.IsHitTestVisible=false;
        card.Box(0,0,435,83,"#FA101C27",12,Line);
        card.Icon("info",19,29,23,Mint);
        card.T(title,56,12,358,15,Mint,650);
        card.T(message,56,40,359,15,Text,550);
        Animate(card);toastTimer.Start();
    }
    Button? lastButton;
    static void ButtonMotion(Button button,bool over)
    {
        if(!button.IsEnabled||!button.IsVisible||button.Content is not Canvas face)return;
        if(face.RenderTransform is not TranslateTransform lift){
            if(!over)return;
            face.RenderTransform=lift=new TranslateTransform();
        }
        lift.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(over?-1.4:0,TimeSpan.FromMilliseconds(over?115:135)){
            EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
    }
}
