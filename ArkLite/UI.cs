using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Runtime.CompilerServices;

namespace ArkLite;

internal static class Ui
{
    internal const double W=1120,H=798;
    internal const string Bg="#0D131B",Card="#161F2A",Wash="#1D2A37",Line="#303F4D",Text="#F5F8FC",Sub="#B5C4D2",Muted="#96A9BC",Mint="#61E5C8",Deep="#123D3C",Gold="#FFC080",Danger="#FF9687",Ink="#062923";
    internal static readonly FontFamily Normal=new("Segoe UI");
    internal static readonly FontFamily Display=new("Bahnschrift");
    internal static readonly FontFamily Heavy=new("Segoe UI Black");
    private static readonly Dictionary<string,SolidColorBrush> colors=[];
    // Keep a measured size only as long as the original label is in use.
    // No long-lived collection of server names, paths, IDs or progress text.
    readonly record struct FitKey(double Width,double Height,double Size,int Weight,bool Wrap,FontFamily Face);
    sealed class Fit { internal FitKey Key; internal double Size; }
    static readonly ConditionalWeakTable<string,Fit> fits=new();
    internal static int Accent;
    internal static readonly string[] Accents=["#61E5C8","#7DD2FF","#FFCA80"];
    internal static SolidColorBrush B(string key)
    {
        if(Accent is 1 or 2){
            bool ice=Accent==1;
            key=key switch{
                Mint=>Accents[Accent],Deep or "#123332" or "#163537" or "#20413F" or "#204943"=>ice?"#173A56":"#4D3924",
                Ink=>ice?"#081B2C":"#291B0A",Bg=>ice?"#091321":"#161410",Card=>ice?"#122337":"#26221E",
                Wash=>ice?"#203650":"#372F27",Line=>ice?"#304962":"#51463D",Sub=>ice?"#B7CBDF":"#D4C7B7",
                Muted=>ice?"#96B0CD":"#BBAE9B","#0A1017"=>ice?"#070F1B":"#120F0C","#111C25"=>ice?"#0F1F30":"#211C19",
                "#101B25"=>ice?"#0D1B2F":"#201D18",_=>key};
        }
        if(colors.TryGetValue(key,out var brush))return brush;
        brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(key));brush.Freeze();colors[key]=brush;return brush;
    }
    internal static T At<T>(this Canvas c,T child,double x,double y,double w,double h) where T:FrameworkElement
    {
        child.Width=w;child.Height=h;Canvas.SetLeft(child,x);Canvas.SetTop(child,y);c.Children.Add(child);return child;
    }
    internal static Canvas Panel(this Canvas c,double x,double y,double w,double h,string? bg=null)
        =>c.At(new Canvas{Background=bg==null?null:B(bg)},x,y,w,h);
    internal static Border Box(this Canvas c,double x,double y,double w,double h,string fill,double r=10,string? stroke=null,double border=1)
        =>c.At(new Border{Background=B(fill),CornerRadius=new CornerRadius(r),BorderBrush=stroke==null?null:B(stroke),BorderThickness=new Thickness(stroke==null?0:border)},x,y,w,h);
    internal static TextBlock T(this Canvas c,string value,double x,double y,double width,double size=15,string color=Text,int weight=400,
        TextAlignment align=TextAlignment.Left,double? height=null,bool wrap=false,FontFamily? face=null)
    {
        var block=new TextBlock{Text=value,FontFamily=face??Normal,FontSize=size,Foreground=B(color),FontWeight=FontWeight.FromOpenTypeWeight(weight),
            TextWrapping=wrap?TextWrapping.Wrap:TextWrapping.NoWrap,TextTrimming=TextTrimming.CharacterEllipsis,TextAlignment=align,LineHeight=wrap?size*1.45:double.NaN};
        double available=height??Math.Ceiling(size*1.55+2);
        if(value.Length>0){
            var key=new FitKey(width,available,size,weight,wrap,face??Normal);
            var cached=fits.GetValue(value,static _=>new());
            if(cached.Key==key){
                if(cached.Size!=size){
                    block.FontSize=cached.Size;
                    if(wrap)block.LineHeight=cached.Size*1.36;
                }
            }else{
                double min=Math.Max(11.5,size*.78);
                while(block.FontSize>min){
                    block.Measure(new Size(wrap?width:double.PositiveInfinity,double.PositiveInfinity));
                    if((wrap||block.DesiredSize.Width<=width+.25)&&block.DesiredSize.Height<=available+1.25)break;
                    block.FontSize=Math.Max(min,block.FontSize-.5);
                    if(wrap)block.LineHeight=block.FontSize*1.36;
                }
                cached.Key=key;cached.Size=block.FontSize;
            }
            if(block.FontSize<size)block.ToolTip=value;
        }
        return c.At(block,x,y,width,available);
    }
    internal static void Para(this Canvas c,string value,double x,double y,double width,double height,double size=15,string color=Sub)
        =>c.T(value,x,y,width,size,color,400,TextAlignment.Left,height,true);
    internal static Border Dot(this Canvas c,double x,double y,double diameter,string fill)=>c.Box(x,y,diameter,diameter,fill,diameter/2);
    internal static void Rule(this Canvas c,double x,double y,double width)=>c.Box(x,y,width,1,Line,0);
    static readonly Dictionary<string,Geometry> shapes=[];
    static readonly Dictionary<(string,Color,double),DrawingBrush> icons=[];
    static readonly Dictionary<Color,DrawingBrush> logos=[];
    static DrawingBrush Vector(Drawing drawing,int size)
    {
        var brush=new DrawingBrush(drawing){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new(0,0,size,size),Stretch=Stretch.Fill};
        brush.Freeze();return brush;
    }
    internal static void Toggle(this Canvas c,double x,double y,bool state)
    {
        c.Box(x,y,40,22,state?Mint:"#334555",11);
        c.Dot(x+(state?21:3),y+3,16,state?Ink:"#C2D2DD");
    }
    internal static void Icon(this Canvas c,string name,double x,double y,double sz=20,string color=Text,double stroke=1.75)
    {
        string data=name switch{
            "up"=>"M5 15L12 8 19 15",
            "search"=>"M18 10A7 7 0 1 1 4 10A7 7 0 1 1 18 10 M16 15L22 21",
            "undo"=>"M9 4L3 10 9 16 M4 10H14Q21 10 21 17V20",
            "globe"=>"M2 12A10 10 0 1 0 22 12A10 10 0 1 0 2 12 M2 12H22 M12 2C5.8 7 5.8 17 12 22C18.2 17 18.2 7 12 2Z",
            "people"=>"M8 4A4 4 0 1 1 7.99 4 M1 21V19Q1 15 8 15T15 19V21 M15 4A4 4 0 0 1 15 12 M17 15Q23 15 23 20",
            "rack"=>"M3 4H21V10H3Z M3 14H21V20H3Z M6 7H7 M10 7H11 M6 17H7 M10 17H11",
            "sound"=>"M3 9H7L12 4V20L7 15H3Z M16 8Q20 12 16 16 M19 5Q26 12 19 19",
            "grid"=>"M3 3H10V10H3Z M14 3H21V10H14Z M3 14H10V21H3Z M14 14H21V21H14Z",
            "save"=>"M3 4H17L21 8V21H3Z M7 4V11H16V4 M7 21V15H17V21",
            "broom"=>"M21 2L11 12 M8 9L15 16 9 22Q4 20 2 15Z M4 18L7 15 M8 20L10 18 M14 21H22",
            "console"=>"M4 5L11 12 4 19 M12 19H21",
            "copy"=>"M8 8H21V21H8Z M4 16H3V3H16V4",
            "share"=>"M12 3V15 M7 8L12 3 17 8 M4 12V21H20V12",
            "stop"=>"M5 5H19V19H5Z",
            "leaf"=>"M4 19C-1 6 13 7 21 2C22 12 18 23 6 19 M2 22L15 10 M10 15V11",
            "settings"=>"M10 2H14L14.7 4.4 17 5.5 19.3 4.5 21.6 8 19.8 10V14L21.6 16 19.3 19.5 17 18.5 14.7 19.6 14 22H10L9.3 19.6 7 18.5 4.7 19.5 2.4 16 4.2 14V10L2.4 8 4.7 4.5 7 5.5 9.3 4.4Z M12 8.2A3.8 3.8 0 1 1 11.99 8.2",
            "art"=>"M3 6Q3 4 5 4H19Q21 4 21 6V18Q21 20 19 20H5Q3 20 3 18Z M3 17L9 11 13 15 16 12 21 17 M16 7A1.5 1.5 0 1 1 15.99 7",
            "peak"=>"M2 19L10 4 19 19Z M14 11L17 6 23 19H17 M7 10L10 12 12 9",
            "economy"=>"M4 5L11 12 15 8 21 17 M14 17H21V10 M4 20H9",
            "pulse"=>"M2 12H7L10 3 14 21 17 12H22",
            "package"=>"M12 2L22 7 22 17 12 22 2 17 2 7Z M2 7L12 12 22 7 M12 12L12 22 M7 4.5L17 9.5",
            "download"=>"M12 3V15 M7 10L12 15 17 10 M3 14V19Q3 21 5 21H19Q21 21 21 19V14",
            "maps"=>"M2 6L9 3 15 6 22 3V18L15 21 9 18 2 21Z M9 3V18 M15 6V21",
            "disk"=>"M3 13L5 5Q5.4 4 7 4H17Q18.6 4 19 5L21 13V18Q21 20 19 20H5Q3 20 3 18Z M3 13H21 M6 16.5H7 M10 16.5H11",
            "check"=>"M4.5 12L10 17.5 20 6.5",
            "lock"=>"M5 11Q5 9 7 9H17Q19 9 19 11V19Q19 21 17 21H7Q5 21 5 19Z M8 9V6A4 4 0 0 1 16 6V9 M12 14V16",
            "expand"=>"M7 10L12 15 17 10",
            "next"=>"M9 5L16 12 9 19",
            "arrow"=>"M3 12H21 M14 5L21 12 14 19",
            "external"=>"M13 3H21V11 M21 3L11 13 M10 5H5Q3 5 3 7V19Q3 21 5 21H17Q19 21 19 19V14",
            "back"=>"M20 12H4 M11 5L4 12 11 19",
            "play"=>"M6 3.8Q6 2.2 7.4 3L21 11Q22.5 12 21 13L7.4 21Q6 21.8 6 20.2Z",
            "restore"=>"M3 10A9 9 0 1 1 5 18 M3 4V10H9 M12 7V12L15 15",
            "close"=>"M5 5L19 19 M19 5L5 19",
            "minus"=>"M4 12H20",
            "add"=>"M4 12H20 M12 4V20",
            "help"=>"M12 2A10 10 0 1 1 11.99 2 M9 9A3 3 0 1 1 13 11.8Q12 12.3 12 14 M12 17H12.1",
            "info"=>"M12 2A10 10 0 1 1 11.99 2 M12 11V17 M12 7H12.1",
            "shield"=>"M12 2L21 6V11Q21 18 12 22Q3 18 3 11V6Z M8 12L11 15 16 9",
            "fast"=>"M14 2L4 14H11L10 22 20 10H13Z",
            "balance"=>"M3 7H7 M11 7H21 M3 17H13 M17 17H21 M9 4A3 3 0 1 1 8.99 4 M15 14A3 3 0 1 1 14.99 14",
            "max"=>"M12 2L22 7 12 12 2 7Z M2 12L12 17 22 12 M2 17L12 22 22 17",
            "folder"=>"M3 6Q3 4 5 4H10L13 7H20Q22 7 22 9V18Q22 20 20 20H5Q3 20 3 18Z M3 10H22",
            "scan"=>"M3 9V5Q3 3 5 3H9 M15 3H19Q21 3 21 5V9 M21 15V19Q21 21 19 21H15 M9 21H5Q3 21 3 19V15 M3 12H21",
            "monitor"=>"M3 5Q3 3 5 3H19Q21 3 21 5V15Q21 17 19 17H5Q3 17 3 15Z M12 17V21 M7 21H17",
            "qr"=>"M3 3H10V10H3Z M14 3H21V10H14Z M3 14H10V21H3Z M14 14H17V17H21 M14 20V21 M21 21H20",
            "pause"=>"M8 5V19 M16 5V19",
            "refresh"=>"M21 10A9 9 0 0 0 5 6L3 9 M3 3V9H9 M3 14A9 9 0 0 0 19 18L21 15 M21 21V15H15",
            "branch"=>"M6 3V15A5 5 0 0 0 11 20H18 M6 14Q6 9 12 9H16 M18 6A3 3 0 1 1 17.99 6 M18 17A3 3 0 1 1 17.99 17",
            "online"=>"M12 2A10 10 0 1 1 11.99 2 M2 12H22 M12 2C6 8 6 16 12 22C18 16 18 8 12 2",
            "clock"=>"M12 2A10 10 0 1 1 11.99 2 M12 6V12L16 14",
            "news"=>"M4 4H17V20H5Q3 20 3 18V4Z M17 9H21V18Q21 20 19 20H16 M7 8H13 M7 12H13 M7 16H11",
            "shrink"=>"M3 8H8V3 M16 3V8H21 M21 16H16V21 M8 21V16H3",
            "enlarge"=>"M3 9V3H9 M15 3H21V9 M21 15V21H15 M9 21H3V15",
            "game"=>"M8 6H16Q20 6 21 12L22 18Q22 22 18 19L15 16H9L6 19Q2 22 2 18L3 12Q4 6 8 6Z M6 11H10 M8 9V13 M15 12H15.1 M18 10H18.1",
            _=>"M12 2A10 10 0 1 1 11.99 2"
        };
        if(!shapes.TryGetValue(name,out var shape)){
            shape=Geometry.Parse(data);shape.Freeze();shapes.Add(name,shape);
        }
        var ink=B(color);
        var key=(name,ink.Color,stroke);
        if(!icons.TryGetValue(key,out var icon)){
            var pen=new Pen(ink,stroke){LineJoin=PenLineJoin.Round,StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
            icons.Add(key,icon=Vector(new GeometryDrawing(name=="play"?ink:null,pen,shape),24));
        }
        c.At(new Border{Background=icon,IsHitTestVisible=false},x,y,sz,sz);
    }
    internal static void Logo(this Canvas c,double x,double y,double size)
    {
        var key=B(Mint).Color;
        if(!logos.TryGetValue(key,out var image)){
            var plate=new DrawingGroup();
            foreach(var pair in new[]{("M16 1L30 9 16 17 2 9Z",Mint),("M2 13L16 21 30 13V18L16 26 2 18Z","#39ABAB"),("M2 21L16 29 30 21V24L16 32 2 24Z","#23768C"),("M11 9L16 6 21 9 16 12Z",Bg)})
                plate.Children.Add(new GeometryDrawing(B(pair.Item2),null,Geometry.Parse(pair.Item1)));
            logos.Add(key,image=Vector(plate,32));
        }
        c.At(new Border{Background=image,IsHitTestVisible=false},x,y,size,size);
    }
    internal static T Hint<T>(this T element,string text) where T:FrameworkElement
    {
        if(string.IsNullOrWhiteSpace(text))return element;
        element.ToolTip=text;
        AutomationProperties.SetHelpText(element,text);
        ToolTipService.SetInitialShowDelay(element,380);
        ToolTipService.SetShowDuration(element,14000);
        ToolTipService.SetShowOnDisabled(element,true);
        ToolTipService.SetBetweenShowDelay(element,100);
        return element;
    }
    internal static Button Hit(this Canvas c,string label,double x,double y,double w,double h,Action action,
        string bg="Transparent",string? outline=null)
    {
        var content=new Canvas{Width=w,Height=h,IsHitTestVisible=false};
        var btn=new Button{Tag=label,Content=content,Style=(Style)Application.Current.FindResource("Flat"),
            BorderBrush=outline==null?null:B(outline),BorderThickness=new Thickness(outline==null?0:1),Background=B(bg)};
        AutomationProperties.SetName(btn,label);
        if(HelpHints.Find(label) is {} help)btn.Hint(help);
        btn.Click+=(_,_)=>action();
        return c.At(btn,x,y,w,h);
    }
    internal static Canvas Face(this Button btn)=>(Canvas)btn.Content;
    internal static Button Action(this Canvas c,string title,double x,double y,double w,double h,Action click,string icon="",
        bool accent=false,bool subtle=false,string? tint=null,double fs=15)
    {
        var button=c.Hit(title,x,y,w,h,click,accent?Mint:subtle?"Transparent":Wash,accent||subtle?null:Line);
        string fg=tint??(accent?Ink:Text);
        var stack=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
        if(icon.Length>0){
            Canvas holder=new(){Width=26,Height=22};holder.Icon(icon,0,1,20,fg,accent?2.15:1.8);stack.Children.Add(holder);
        }
        stack.Children.Add(new TextBlock{Text=title,FontFamily=Normal,FontSize=fs,FontWeight=accent?FontWeights.Bold:FontWeights.SemiBold,Foreground=B(fg),VerticalAlignment=VerticalAlignment.Center});
        var fit=new Viewbox{Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,Child=stack,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        button.Face().At(new Grid{Children={fit}},6,0,w-12,h);
        return button;
    }
    internal static Button Tool(this Canvas c,string name,string icon,double x,double y,double w,double h,Action click)
    {
        var b=c.Hit(name,x,y,w,h,click);b.Face().Icon(icon,(w-18)/2,(h-18)/2,18,Sub);if(b.ToolTip==null)b.Hint(name);return b;
    }
    internal static void Mark(this Canvas c,double x,double y,bool selected,bool round=false)
    {
        c.Box(x,y,20,20,selected?Mint:"#131D26",round?10:5,selected?Mint:"#566D7B",1.35);
        if(selected)c.Icon("check",x+2,y+2,16,Ink,3);
    }
    internal static BitmapImage Banner(bool classic)
    {
        var img=new BitmapImage();img.BeginInit();
        img.UriSource=new Uri("pack://application:,,,/ArkLite;component/Assets/"+(classic?"Island":"Dawn")+".png",UriKind.Absolute);
        img.DecodePixelWidth=1500;
        img.CacheOption=BitmapCacheOption.OnLoad;
        img.EndInit();img.Freeze();return img;
    }
}
