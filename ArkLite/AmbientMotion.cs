using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using static ArkLite.Ui;

namespace ArkLite;

// All the decorative points share one controllable clock. A hidden window and
// a page obscured by a dialog do not need continuous composition or layout.
internal sealed class AmbientMotion:IDisposable
{
    readonly ClockGroup group;
    bool running=true;
    internal AmbientMotion(Canvas photo)
    {
        var particles=photo.Panel(0,0,photo.Width,photo.Height);particles.IsHitTestVisible=false;
        var timeline=new ParallelTimeline();
        Timeline.SetDesiredFrameRate(timeline,24);
        var bindings=new List<(IAnimatable Target,DependencyProperty Property)>(63);
        void Track(IAnimatable target,DependencyProperty property,double end,TimeSpan time,bool reverse=false){
            bindings.Add((target,property));
            timeline.Children.Add(new DoubleAnimation(0,end,time){AutoReverse=reverse,RepeatBehavior=RepeatBehavior.Forever});
        }
        var random=new Random(273);
        for(int i=0;i<21;i++){
            double x=340+random.NextDouble()*680,y=photo.Height*(.15+.84*random.NextDouble());
            var p=particles.Dot(x,y,random.NextDouble()*2.35+1,"#FFE7AB");p.Opacity=0;
            int ms=random.Next(4300,9600);
            var shift=new TranslateTransform();p.RenderTransform=shift;
            var dur=TimeSpan.FromMilliseconds(ms);
            Track(shift,TranslateTransform.XProperty,random.Next(15,70),dur);
            Track(shift,TranslateTransform.YProperty,-random.Next(26,76),dur);
            Track(p,UIElement.OpacityProperty,.38+random.NextDouble()*.39,TimeSpan.FromMilliseconds(ms/2d),true);
        }
        group=timeline.CreateClock();
        for(int i=0;i<bindings.Count;i++){
            var item=bindings[i];
            item.Target.ApplyAnimationClock(item.Property,(AnimationClock)group.Children[i]);
        }
    }
    internal void Enable(bool enabled)
    {
        if(running==enabled)return;
        if(enabled)group.Controller!.Resume();else group.Controller!.Pause();
        running=enabled;
    }
    public void Dispose()=>group.Controller!.Remove();
}
