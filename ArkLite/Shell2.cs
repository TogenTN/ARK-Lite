using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed record WorldStart(string Root,string Map,string Save,DateTime Utc);
internal enum Deck { Game, Friends, Host, Tools }
internal sealed record WorkspaceOptions(bool Motion=true,bool Audio=false,int Accent=0,
    string? CustomRoot=null,ServerPlan? Last=null,List<Together>? Servers=null,bool Snapshots=false,
    string? AutoFolder=null,string? AutoRoot=null,List<ServerPlan>? Presets=null,string? Language=null,string? ApprovedStart=null,
    WorldStart[]? Started=null,bool NotifyReleases=true,long ReviewedCrash=0,PlayTarget? Recent=null,long RecentUtc=0,
    AutoPolicy? Retention=null,string? AutoFingerprint=null,string? AutoArchive=null);
internal sealed partial class Launcher
{
    Deck page;
    bool details;
    void Details(){details=true;Draw();}
    WorkspaceOptions settings=new();
    static string WorkspaceFile=>Path.Combine(LocalStore.Folder,"workspace-v25.json");
    string? customRoot;
    readonly List<Together> friends=[];
    readonly List<ServerPlan> worlds=[];
    ServerPlan? hostPlan;
    LocalServer? mine;
    Together? friend;
    string? configuredRoot;
    string? GameRoot=>installed?.Lib.Game;
    string? ServerRoot=>customRoot??GameRoot;
    string? AccountsRoot(string? root)=>root==null?null:(installed!=null&&root==installed.Lib.Game?installed.Lib.Work:Path.Combine(root,"ArkLite-346110"));
    string BackupFolder(string root)=>Path.Combine(AccountsRoot(root)!,"Worlds");
    static bool EqualRoot(string? a,string? b)=>string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    static string[] AccentNames=>[L.S("Мята"),L.S("Лёд"),L.S("Янтарь")];
    readonly DispatcherTimer monitor=new(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(1700)};
    readonly DispatcherTimer snapshots=new(DispatcherPriority.Background){Interval=TimeSpan.FromMinutes(30)};
    string? startInvite;
    System.Media.SoundPlayer? click;
    bool Fx=>!preview&&settings.Motion&&SystemParameters.ClientAreaAnimation;
    internal static string WorkspacePath(string folder)=>new[]{"workspace-v25.json","workspace-v24.json","workspace-v21.json","workspace-v2.json"}
        .Select(n=>Path.Combine(folder,n)).FirstOrDefault(File.Exists)??Path.Combine(folder,"workspace-v25.json");
    void Init2(string? start)
    {
        if(preview)return;
        L.Select(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        try{
            string file=WorkspacePath(LocalStore.Folder);
            if(File.Exists(file)){
                var cfg=LocalStore.Read<WorkspaceOptions>(file);
                if(!string.IsNullOrEmpty(cfg.Language))L.Select(cfg.Language);
                settings=cfg with{Accent=Math.Clamp(cfg.Accent,0,2)};Ui.Accent=settings.Accent;
                if(!string.IsNullOrEmpty(cfg.CustomRoot)&&Path.IsPathFullyQualified(cfg.CustomRoot)&&!cfg.CustomRoot.StartsWith(@"\\")&&
                   File.Exists(GameSettings.Exe(cfg.CustomRoot)))customRoot=cfg.CustomRoot;
                if(cfg.Servers!=null)foreach(var f in cfg.Servers.Take(100))if(f!=null)friends.Add(f.Checked());
                if(cfg.Presets!=null)foreach(var p in cfg.Presets.Take(60))if(p!=null)worlds.Add(p.Checked());
                hostPlan=cfg.Last?.Checked();configuredRoot=ServerRoot;friend=friends.FirstOrDefault();
                if(file!=WorkspaceFile&&cfg.Started?.FirstOrDefault(x=>x!=null&&EqualRoot(x.Root,ServerRoot)) is {} prior)
                    settings=settings with{Recent=PlayTarget.Local(prior.Root,prior.Map,prior.Save),RecentUtc=prior.Utc.Ticks};
                if(settings.Recent is {Valid:false})settings=settings with{Recent=null};
                if(settings.Retention is {Valid:false})settings=settings with{Snapshots=false,Retention=null};
            }
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or JsonException){
            settings=new();Ui.Accent=0;worlds.Clear();friends.Clear();hostPlan=null;
        }
        InitContacts();InitUpdates();
        monitor.Tick+=async(_,_)=>await ReadMeters();
        snapshots.Tick+=(_,_)=>ScheduledBackup();
        if(settings.Snapshots)snapshots.Start();
        Closed+=(_,_)=>{monitor.Stop();snapshots.Stop();live?.Dispose();click?.Dispose();};
        AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent,new RoutedEventHandler((_,_)=>{
            if(settings.Audio)PlayClick();
        }),true);
        AllowDrop=true;
        DragOver+=(_,e)=>{e.Effects=current==null&&Incoming(e.Data)!=null?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
        Drop+=(_,e)=>{
            if(current==null&&modal.Visibility!=Visibility.Visible&&Incoming(e.Data) is string file)Receive(file);
            e.Handled=true;
        };
        startInvite=start;
        ContentRendered+=(_,_)=>{ProbeCrashes();if(startInvite is {} path){startInvite=null;Receive(path);}};
    }
    static string? Incoming(IDataObject data)=>data.GetData(DataFormats.FileDrop) is string[] {Length:1} list&&list[0].EndsWith(".arklite",StringComparison.OrdinalIgnoreCase)?list[0]:null;
    void Save2()
    {
        if(preview)return;
        settings=settings with{Language=L.Code,Last=hostPlan,CustomRoot=customRoot,Servers=friends.ToList(),Presets=worlds.ToList()};
        LocalStore.Save(WorkspaceFile,settings);
    }
    void PlayClick()
    {
        try{
            if(click==null){
                // Short non-musical UI tick, synthesized from a single damped noise impulse.
                var ms=new MemoryStream();using var writer=new BinaryWriter(ms,Encoding.ASCII,true);
                const int count=1280;
                writer.Write("RIFF"u8);writer.Write(36+count*2);writer.Write("WAVEfmt "u8);writer.Write(16);
                writer.Write((short)1);writer.Write((short)1);writer.Write(32000);writer.Write(64000);writer.Write((short)2);writer.Write((short)16);
                writer.Write("data"u8);writer.Write(count*2);var random=new Random(52);
                double x=0;
                for(int i=0;i<count;i++){x=.58*x+.42*(random.NextDouble()*2-1);writer.Write((short)(x*5700*Math.Exp(-i/160d)));}
                writer.Flush();ms.Position=0;click=new System.Media.SoundPlayer(ms);click.Load();
            }
            click.Play();
        }catch(Exception e)when(e is InvalidOperationException or TimeoutException or IOException){}
    }
    void Go(Deck dest,bool myGame=false,bool expanded=false)
    {
        if(current!=null&&!folded)return;
        details=expanded;page=dest;if(dest==Deck.Game)home=myGame;
        try{if(!preview)Refresh();Draw();}catch(Exception e){Fault(e);}
    }
    void Header()
    {
        var strip=view.Panel(0,0,W,58,"#0A1017");DragSurface(strip);
        statusSlot=strip.Panel(0,0,211,58);Brand();
        strip.Box(217,17,1,24,Line,0);
        void Tab(string text,double x,double width,Deck deck,string icon,bool mine=false){
            bool active=page==deck;
            var tab=strip.Hit(text,x,6,width,46,()=>Go(deck,mine));
            var f=tab.Face();f.Icon(icon,7,13,20,active?Mint:Muted);
            f.T(text,33,11,width-33,14.5,active?Text:Sub,600);
            if(active)strip.Box(x+5,55,width-10,3,Mint,1.4);
        }
        bool mine=installed!=null;
        Tab(mine?L.S("Моя игра"):L.S("Установка"),240,130,Deck.Game,mine?"game":"download",mine);
        Tab(L.S("Вместе"),386,111,Deck.Friends,"people");
        friendBeacon=strip.Dot(498,25,8,Mint);PaintBeacon();
        Tab(L.S("Сервер"),522,119,Deck.Host,"rack");
        Tab(L.S("Инструменты"),656,145,Deck.Tools,"grid");
        var lang=strip.Hit("Language",816,11,70,36,Languages,Card,Line);
        lang.Face().Icon("globe",9,8,20,Mint);
        lang.Face().T(L.Code.ToUpperInvariant(),34,7,31,14,Text,650);
        lang.ToolTip="Language  ·  "+L.Current.Native+"  ·  Ctrl + L";
        var steam=strip.Hit(L.S("Состояние Steam"),888,9,24,40,()=>{if(!preview)Reload();});
        steam.Face().Dot(8,16,8,client==null?Gold:Mint);steam.ToolTip=client==null?L.S("Steam не найден"):L.S("Steam найден");
        strip.Tool(L.S("Настройки"),"settings",915,8,38,42,Options).ToolTip=L.S("Настройки  ·  Ctrl + ,");
        updateMark=strip.Dot(946,13,7,Gold);updateMark.IsHitTestVisible=false;UpdateBeacon();
        strip.Tool(L.S("Справка"),"help",954,8,38,42,Help).ToolTip=L.S("Справка  ·  F1");
        strip.Box(995,18,1,22,Line,0);
        strip.Tool(L.S("Свернуть"),"minus",1004,8,48,42,()=>WindowState=WindowState.Minimized);
        strip.Tool(L.S("Закрыть"),"close",1058,8,48,42,Close);
    }
    void Animate(Canvas c)
    {
        if(!Fx)return;
        var fade=new DoubleAnimation(.68,1,TimeSpan.FromMilliseconds(170)){FillBehavior=FillBehavior.Stop};
        c.BeginAnimation(OpacityProperty,fade);
    }
    void Specks(Canvas photo)
    {
        if(!Fx||WindowState==WindowState.Minimized)return;
        var particles=photo.Panel(0,0,photo.Width,photo.Height);particles.IsHitTestVisible=false;
        var random=new Random(273);
        for(int i=0;i<21;i++){
            double x=340+random.NextDouble()*680,y=photo.Height*(.15+.84*random.NextDouble());
            var p=particles.Dot(x,y,random.NextDouble()*2.35+1,"#FFE7AB");
            int ms=random.Next(4300,9600);
            var shift=new TranslateTransform();p.RenderTransform=shift;
            var dur=TimeSpan.FromMilliseconds(ms);
            shift.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(0,random.Next(15,70),dur){RepeatBehavior=RepeatBehavior.Forever});
            shift.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(0,-random.Next(26,76),dur){RepeatBehavior=RepeatBehavior.Forever});
            p.BeginAnimation(OpacityProperty,new DoubleAnimation(0,.38+random.NextDouble()*.39,TimeSpan.FromMilliseconds(ms/2d)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever});
        }
    }
    void WorkspaceHero(string eyebrow,string title,string subtitle,bool night=false)
    {
        var photo=view.Panel(0,58,W,170,Bg);photo.ClipToBounds=true;DragSurface(photo);
        photo.At(new Image{Source=HeroPicture,Stretch=Stretch.Fill},0,classic?-34:-20,W,W/3);
        photo.At(new Border{Background=new LinearGradientBrush{StartPoint=new(0,0),EndPoint=new(1,0),
            GradientStops={new(B("#F50B131C").Color,.06),new(B("#C20B131C").Color,.40),new(B("#180B131C").Color,.76)}}},0,0,W,170);
        photo.At(new Border{Background=new LinearGradientBrush(B("#000D131B").Color,B(Bg).Color,90)},0,72,W,98);
        Specks(photo);
        photo.Box(37,28,20,3,Mint,1);photo.T(eyebrow,67,19,536,13,Mint,700);
        photo.T(title,34,44,689,37,Text,750);
        photo.T(subtitle,37,107,690,15,"#D5E2EB",500);
        var art=photo.Hit(L.S("Сменить фон"),1037,98,46,38,ChangePicture,"#C40D161E","#62516A76");
        art.Face().Icon("art",13,9,20,Text);art.ToolTip=L.S("Сменить фон");
    }
    void Draw()
    {
        if(current!=null&&!folded)return;
        monitor.Stop();livePaint=null;paintFriends=null;Dismiss();view.Children.Clear();Header();
        try{
            if(!details&&page!=Deck.Tools)SimplePage();
            else if(page==Deck.Friends)FriendsView();
            else if(page==Deck.Host)HostView();
            else if(page==Deck.Tools)ToolsView();
            else{Hero();if(home)MyGame();else Installer();}
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException or Win32Exception or ArgumentException){
            view.Action(L.S("К игре"),430,470,260,50,()=>Go(Deck.Game,true),"game",true);
            Info(L.S("Не получилось открыть раздел"),Program.SafeError(e),Dismiss);
        }
        if(livePaint!=null&&!preview){monitor.Start();_=ReadMeters();}
        Animate(view);
    }
    void Options()
    {
        var c=Dialog(L.S("Настройки лаунчера"),670,659);
        void Apply(){Save2();Draw();Options();}
        void ToggleAt(int y,string name,string hint,bool enabled,Action flip,string icon){
            var row=c.Hit(name,24,y,622,78,flip).Face();
            row.Icon(icon,6,11,23,Mint);row.T(name,42,8,452,17,Text,650);
            row.T(hint,42,39,558,14,Sub);row.Toggle(573,13,enabled);
        }
        ToggleAt(76,L.S("Щадящая обработка"),L.S("Один файл за раз. При установке по частям до двух запросов."),quiet,()=>{quiet=!quiet;SavePreferences();Apply();},"leaf");
        ToggleAt(157,L.S("Плавные переходы"),L.S("Светлячки на панораме и плавное появление окон."),settings.Motion,()=>{settings=settings with{Motion=!settings.Motion};Apply();},"art");
        ToggleAt(238,L.S("Звуки интерфейса"),L.S("Короткий щелчок при нажатии на кнопку."),settings.Audio,()=>{settings=settings with{Audio=!settings.Audio};Apply();},"sound");
        c.Rule(30,323,610);
        c.T(L.S("Фон"),31,343,128,16,Text,600);
        Switch(c,169,336,471,L.S("Рассвет"),L.S("Тираннозавр"),classic,b=>{classic=b;SavePreferences();Apply();});
        c.T(L.S("Цвет"),31,409,125,16,Text,600);
        for(int i=0;i<3;i++){
            int id=i;bool on=settings.Accent==i;
            var cell=c.Hit(AccentNames[i],169+i*160,400,151,45,()=>{Ui.Accent=id;settings=settings with{Accent=id};Apply();},on?Deep:Card,on?Mint:Line).Face();
            cell.Dot(18,16,13,Ui.Accents[i]);cell.T(AccentNames[i],40,10,100,15,Text,600);
        }
        c.T(quiet?L.S("Щадящий режим включён · Вкл."):L.S("Щадящий режим выключен · Выкл."),31,469,606,14,Sub);
        c.Action(UpgradeOffered?L.S("Доступно обновление"):L.S("Обновления ARK Lite"),25,503,617,49,Updates,"refresh",false,false,UpgradeOffered?Gold:Text);
        c.Action(L.S("Язык")+"   ·   "+L.Current.Native,25,577,355,50,Languages,"globe",false,true,Mint);
        c.Action(L.S("Готово"),434,577,206,50,Dismiss,"check",true);
    }
}
