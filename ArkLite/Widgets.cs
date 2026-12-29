using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static ArkLite.Ui;
namespace ArkLite;

internal static class Widgets
{
    static BitmapSource? atlas;
    static readonly Dictionary<int,BitmapSource> crops=[];
    static readonly ImageBrush?[] scenes=new ImageBrush?[12];
    internal static BitmapSource Biome(int id)
    {
        id=Math.Clamp(id,0,11);
        if(crops.TryGetValue(id,out var got))return got;
        if(atlas==null){
            var b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;
            b.UriSource=new Uri("pack://application:,,,/ArkLite;component/Assets/Biomes.png");b.EndInit();b.Freeze();atlas=b;
        }
        int width=atlas.PixelWidth/4,height=atlas.PixelHeight/3;
        var pic=new CroppedBitmap(atlas,new Int32Rect(id%4*width+3,id/4*height+4,width-6,height-9));pic.Freeze();
        return crops[id]=pic;
    }
    internal static Border Scene(this Canvas c,int id,double x,double y,double w,double h,double radius=9)
    {
        id=Math.Clamp(id,0,scenes.Length-1);
        if(scenes[id]==null){
            var brush=new ImageBrush(Biome(id)){Stretch=Stretch.UniformToFill,AlignmentY=AlignmentY.Center};
            brush.Freeze();scenes[id]=brush;
        }
        return c.At(new Border{Background=scenes[id],CornerRadius=new(radius)},x,y,w,h);
    }
    internal static TextBox Field(this Canvas c,string label,string value,double x,double y,double width,int length=100,bool multiline=false)
    {
        if(label.Length>0)c.T(label,x,y,width,16,Sub,600);
        var box=new TextBox{Text=value,FontFamily=Normal,FontSize=16,Foreground=B(Text),CaretBrush=B(Mint),Background=B("#0B151F"),BorderBrush=B("#405161"),
            BorderThickness=new Thickness(1),Padding=new Thickness(11,5,10,5),VerticalContentAlignment=VerticalAlignment.Center,MaxLength=length,
            AcceptsReturn=multiline,TextWrapping=multiline?TextWrapping.Wrap:TextWrapping.NoWrap,VerticalScrollBarVisibility=multiline?ScrollBarVisibility.Auto:ScrollBarVisibility.Hidden,
            SelectionBrush=B("#327575")};
        System.Windows.Automation.AutomationProperties.SetName(box,label);
        if(!multiline)box.Style=(Style)Application.Current.FindResource("Editor");
        if(HelpHints.Find(label) is {} help)box.Hint(help);
        return c.At(box,x,y+(label.Length>0?25:0),width,multiline?80:42);
    }
    internal static PasswordBox Secret(this Canvas c,string label,double x,double y,double width){
        c.T(label,x,y,width,16,Sub,600);
        var field=new PasswordBox{FontSize=16,MaxLength=256,Foreground=B(Text),CaretBrush=B(Mint),Background=B("#0B151F"),BorderBrush=B("#405161"),
            BorderThickness=new Thickness(1),Padding=new Thickness(11,5,10,5),VerticalContentAlignment=VerticalAlignment.Center};
        field.Style=(Style)Application.Current.FindResource("Editor");
        System.Windows.Automation.AutomationProperties.SetName(field,label);
        return c.At(field,x,y+26,width,42);
    }
    internal static ComboBox SelectOne(this Canvas c,string label,IReadOnlyList<string> labels,int index,double x,double y,double width)
    {
        if(label!="")c.T(label,x,y,width,16,Sub,600);
        var box=new ComboBox{FontSize=16,ItemsSource=labels,SelectedIndex=index,MaxDropDownHeight=282,
            Style=(Style)Application.Current.FindResource("Pick")};
        System.Windows.Automation.AutomationProperties.SetName(box,label);
        if(HelpHints.Find(label) is {} help)box.Hint(help);
        return c.At(box,x,y+(label==""?0:25),width,42);
    }
    internal static Action Validate(this Canvas c,double y,double height,Action save)
    {
        Canvas? message=null;
        return ()=>{
            if(message!=null){c.Children.Remove(message);message=null;}
            try{save();}
            catch(InvalidDataException e){
                double width=c.Width-60;
                message=c.Panel(30,y,width,height);
                message.Box(0,0,width,height,"#34242B",9,"#67404B");
                message.Para(Program.SafeError(e),14,8,width-28,height-10,14,"#FFD6DB");
            }
        };
    }
    internal static void AlignVersion(ComboBox branch,TextBox version,TextBox build)
    {
        branch.SelectionChanged+=(_,_)=>{
            version.Text=branch.SelectedIndex==0?"358.25":"";
            build.Clear();
        };
        version.TextChanged+=(_,_)=>build.Clear();
    }
    internal static void Pager(this Canvas c,int step,int count,int each,double x,double y,Action<int> turn)
    {
        if(count<=each)return;
        if(step>0)c.Tool(L.S("Назад по списку"),"back",x,y,42,36,()=>turn(Math.Max(0,step-1)));
        c.T($"{step+1} / {(count+each-1)/each}",x+42,y+6,85,15,Sub,600,TextAlignment.Center);
        if((step+1)*each<count)c.Tool(L.S("Далее по списку"),"arrow",x+127,y,42,36,()=>turn(step+1));
    }
    internal static Canvas Sheet(this Canvas c,double x,double y,double width,double height)
    {
        c.Box(x,y,width,height,Card,15,Line);return c.Panel(x,y,width,height);
    }
    internal static Button ShortTile(this Canvas c,string title,string detail,string icon,double x,double y,double w,double h,Action action,string color=Mint,string? display=null)
    {
        var b=c.Hit(title,x,y,w,h,action,Card,Line).Hint(detail);
        var face=b.Face();
        face.Box(15,(h-42)/2,42,42,"#223340",10);
        face.Icon(icon,24,(h-24)/2,24,color);
        face.T(display??title,72,(h-29)/2,w-119,19,Text,650);
        face.Icon("next",w-36,(h-18)/2,18,Sub);
        return b;
    }
    internal static Button Tile(this Canvas c,string name,string text,string icon,double x,double y,double w,double h,Action action,string color=Mint)
    {
        var btn=c.Hit(name,x,y,w,h,action,Card,Line);
        var f=btn.Face();f.Box(18,18,42,42,"#223340",10);f.Icon(icon,27,27,24,color);
        f.Icon("next",w-38,26,18,Muted);
        f.T(name,74,20,w-115,18,Text,650);f.Para(text,74,50,w-95,h-53,15,Sub);
        if(btn.ToolTip==null&&!string.IsNullOrWhiteSpace(text))btn.Hint(text);
        return btn;
    }
}
internal sealed partial class Launcher
{
    void Maps()
    {
        var chosen=new HashSet<uint>(selection);
        void Render()
        {
            var c=Dialog(L.S("Выбор карт"),1022,742);
            c.T(L.S("The Island входит в базу. На карточках показан прогноз места после сжатия."),30,65,950,15,Sub);
            int n=0;
            foreach(var p in Catalog.Packs){
                int id=n++;double x=29+(id%3)*325,y=109+(id/3)*122;
                bool active=chosen.Contains(p.Depot),supported=p.Supports(branch);
                var option=c.Hit(supported?p.Title:L.S("Доступно в основной ветке"),x,y,313,111,()=>{
                    if(!supported||p.Depot==Catalog.Base)return;
                    if(!chosen.Add(p.Depot))chosen.Remove(p.Depot);
                    Render();
                });
                var f=option.Face();
                f.Scene(id,1,1,311,109);
                f.Box(1,1,311,109,"Transparent").Background=new LinearGradientBrush(B("#ED06101A").Color,B("#2006101A").Color,0);
                f.Box(1,1,311,109,"Transparent").Background=new LinearGradientBrush(B("#00070D14").Color,B("#CC07121D").Color,90);
                f.Box(0,0,313,111,"Transparent",10,active?Mint:Line,active?2:1);
                f.T(p.Title,16,14,255,19,Text,700);
                if(p.Depot==Catalog.Base||!supported){
                    f.Box(269,12,30,30,"#A3051720",8);f.Icon("lock",274,17,20,active?Mint:Sub);
                }else f.Mark(272,15,active);
                f.T(!supported?L.S("Для основной ветки"):p.Depot==Catalog.Base?L.S("Базовая игра"):p.Paid?L.S("Платное DLC"):L.S("Бесплатное DLC"),16,72,168,13,p.Paid?Gold:Text,600);
                if(supported)f.T("≈ "+Catalog.GiB(p.Estimate(branch,mode)),171,69,126,16,Mint,700,TextAlignment.Right);
                else {f.Box(0,0,313,111,"#710B141D",9);option.ToolTip=L.S("Выбери основную ветку Steam для Aquatica.");}
            }
            var cfg=new Selection(branch,mode,chosen.ToArray());
            c.Rule(29,613,963);
            c.T(L.S("Итого  ≈ ")+Catalog.GiB(cfg.Estimate),30,636,388,22,Text,650);
            c.T(L.S("Загрузка из Steam  ·  ")+Catalog.GiB(cfg.Download),30,678,401,14,Sub);
            c.Action(L.S("Только база"),436,652,146,52,()=>{chosen.Clear();chosen.Add(Catalog.Base);Render();},fs:14);
            c.Action(L.S("Все бесплатные"),596,652,171,52,()=>{chosen.Clear();chosen.UnionWith(Catalog.Packs.Where(x=>x.Supports(branch)&&!x.Paid).Select(x=>x.Depot));Render();},fs:14);
            c.Action(L.S("Применить"),781,652,212,52,()=>{selection.Clear();selection.UnionWith(chosen);Draw();},"check",true);
        }
        Render();
    }
    void Question(string title,string message,string label,Action yes,Action? cancel=null)
    {
        var c=Dialog(title,692,389,cancel);c.Para(message,31,84,627,215,16,Sub);
        c.Action(L.S("Назад"),31,311,194,49,cancel??Dismiss);
        c.Action(label,243,311,417,49,yes,"check",true);
    }
    void Reveal(string path)
    {
        if(preview)return;
        PathRules.CheckNoLinks(path);
        if(!Directory.Exists(path))throw new IOException(L.S("Папка ещё не создана."));
        Process.Start(new ProcessStartInfo(path){UseShellExecute=true})?.Dispose();
    }
    void NotifyCopy(string value,Button button)
    {
        if(preview)return;
        Clipboard.SetText(value);button.ToolTip=L.S("Скопировано");
        var f=button.Face();f.Children.Clear();f.T(L.S("Скопировано"),0,(f.Height-23)/2,f.Width,14,Mint,600,TextAlignment.Center);
    }
    void Feature(Action<Job> work,Action done)=>WorkTask(job=>{work(job);return Task.FromResult(done);});
    void WorkTask(Func<Job,Task<Action>> work,bool pausable=true)=>RunOperation(work,true,pausable);
    void ReadPanel(Func<Job,Task<Action>> work,bool pausable=false)=>RunOperation(work,true,pausable,Operation.Browse);
    static string SizeText(long bytes)=>bytes>=Storage.GiB?Catalog.GiB(bytes):bytes>=(1<<20)?L.F($"{bytes/1048576d:0.#} МиБ"):bytes==0?L.S("0 Б"):L.F($"{Math.Max(1,bytes/1024)} КиБ");
}
