using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using static ArkLite.Ui;

namespace ArkLite;
internal sealed partial class Launcher : Window
{
    internal readonly Canvas Page=new(){Width=W,Height=H,Background=B(Bg),ClipToBounds=true};
    readonly Canvas view=new(){Width=W,Height=H,Background=B(Bg)};
    readonly Canvas modal=new(){Width=W,Height=H,Visibility=Visibility.Collapsed};
    BitmapImage HeroPicture=>Panorama(Jungle);
    readonly DispatcherTimer watch=new(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(12)};
    readonly HashSet<uint> selection=[Catalog.Base];
    readonly List<Library> libraries=[];
    Branch branch=Branch.PreAquatica;
    PackMode mode=PackMode.Max;
    bool staged,home,preview,exitAfter,initial=true;
    string? client;
    Library? library;
    Installed? installed;
    Scan? scan;
    Job? current;
    Action? escape;
    Selection Choice=>new(branch,mode,selection.Order().ToArray());
    internal Launcher(bool example=false,string? initialInvite=null)
    {
        preview=example;
        Title="ARK Lite  ·  Survival Evolved & Ascended";
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.CanMinimize;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;Background=B(Bg);
        var display=SystemParameters.WorkArea;
        double s=Math.Min(1.0,Math.Min((display.Width-30)/W,(display.Height-32)/H));
        Width=W*s;Height=H*s;
        FontFamily=Normal;UseLayoutRounding=true;SnapsToDevicePixels=true;
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Ideal);
        RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);
        Page.Children.Add(view);Page.Children.Add(modal);
        outerRim=Page.Box(0,0,W,H,"Transparent",0,"#34434D");outerRim.IsHitTestVisible=false;
        Content=new Viewbox{Stretch=Stretch.Uniform,Child=Page};
        KeyDown+=(_,e)=>{
            if(e.Key==Key.Escape&&escape!=null){e.Handled=true;escape();}
            else if(e.Key==Key.F5&&(current==null||folded)&&!preview&&modal.Visibility!=Visibility.Visible){e.Handled=true;Reload();}
            else if(e.Key==Key.OemComma&&Keyboard.Modifiers==ModifierKeys.Control&&(current==null||folded)&&modal.Visibility!=Visibility.Visible){e.Handled=true;Options();}
            else if(e.Key==Key.L&&Keyboard.Modifiers==ModifierKeys.Control&&(current==null||folded)&&modal.Visibility!=Visibility.Visible){e.Handled=true;Languages();}
            else if(e.Key==Key.F1&&(current==null||folded)&&modal.Visibility!=Visibility.Visible){e.Handled=true;Help();}
        };
        Closing+=OnClosing;
        watch.Tick+=Tick;
        if(!preview){
            try{
                Refresh();ReadPreferences();Init2(initialInvite);Draw();watch.Start();
                var unfinished=libraries.Select(l=>l.For(AsaInstall.Id)).FirstOrDefault(Delta.PatchLedger.Pending);
                if(unfinished!=null)AsaRecovery(unfinished);
                else if(AsaDelivery.FindPending(libraries) is {} ready)AsaFinishInstall(ready);
            }catch(Exception ex){Draw();Fault(ex);}
        }
    }
    void Refresh()
    {
        client=SteamFiles.Root();
        var libs=SteamFiles.Libraries(client);
        var all=libs.Select(Installed.Read).Where(i=>i!=null).ToList();
        var active=all.FirstOrDefault(i=>i!.Complete)??all.FirstOrDefault();
        var prev=installed;
        libraries.Clear();libraries.AddRange(libs);RefreshDesk();
        if(prev?.Mark!=active?.Mark||prev?.Lib!=active?.Lib)scan=null;
        if(prev?.Lib!=active?.Lib){lastFailure=null;lastMap=null;probedGame=null;lastInventory=null;}
        installed=active;
        var resume=libs.FirstOrDefault(x=>File.Exists(x.Recipe));
        if(initial||library==null||!libs.Contains(library))
            library=active?.Lib??resume??SteamFiles.InstallOrder(libs,l=>l.Free).FirstOrDefault();
        if(initial){
            initial=false;
            home=active!=null;
            if(active?.Complete==true){
                branch=active.Branch??Branch.PreAquatica;
                selection.UnionWith(active.Depots.Keys.Intersect(Catalog.Packs.Where(p=>p.Supports(branch)).Select(p=>p.Depot)));
            }else if(active==null&&resume!=null)ResumeSelection(resume);
        }
    }
    void ResumeSelection(Library lib)
    {
        var old=TransferRecord.Existing(lib);
        if(old==null)return;
        var b=old.Branch=="preaquatica"?Branch.PreAquatica:Branch.Public;
        var m=Catalog.Modes.Single(x=>x.Algo()==old.Mode);
        var chosen=new Selection(b,m,old.Depots);chosen.Validate();
        branch=b;mode=m;selection.Clear();selection.UnionWith(chosen.Depots);staged=true;library=lib;
    }
    void OnClosing(object? sender,CancelEventArgs e)
    {
        if(current==null){EndShortcut();watch.Stop();return;}
        e.Cancel=true;
        if(exitAfter)return;
        if(MessageBox.Show(this,operation==Operation.AsaPatch?L.S("При остановке прогресс сохранится. До завершения или отката не запускай Steam."):
            L.S("Завершить текущий файл и закрыть лаунчер? Уже готовые файлы сохранятся."),"ARK Lite",
            MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes){
            exitAfter=true;StopCurrent();
        }
    }
    internal void Example(int screen)
    {
        if(!preview)throw new InvalidOperationException();
        ResetExample2();
        details=screen<34;
        if(screen>=13){Example2(screen);return;}
        var dummy=new Library(@"D:\SteamLibrary");
        library=dummy;client=@"C:\Steam";libraries.Clear();libraries.Add(dummy);
        installed=null;home=false;waitingSteam=false;selection.Clear();selection.Add(Catalog.Base);branch=Branch.PreAquatica;staged=false;
        mode=PackMode.Max;classic=screen==8;quiet=screen==7;scan=null;measured=null;latest=null;
        if(screen==1)selection.Add(375354);
        if(screen is 2 or 5 or 9 or 10) {
            installed=new Installed(dummy,"preaquatica",19239750,4,Catalog.Packs[0].LegacySize,new(){{346111,1}},"358.25");
            if(screen==9)installed=installed with{Depots=Catalog.Packs.Where(x=>x.Supports(Branch.PreAquatica)).ToDictionary(p=>p.Depot,p=>1UL),Raw=465405461158};
            if(screen==10)measured=new(dummy.Root,installed.Mark,59015599000,0);
            home=true;
        }
        if(screen==4)staged=true;
        Draw();
        if(screen==1)Maps();
        if(screen==3)SteamWizard();
        if(screen==4)ConfirmStaged();
        if(screen==5)Help();
        if(screen==6){operation=Operation.Staged;ProgressView();ShowMeter(new(L.S("Получаю файлы")+" · Evolved","PrimalEarth.uasset",78000000000,Catalog.Packs[0].LegacySize,39000000000,61348,Network:23900000000,Speed:24641536,SecondsLeft:764));}
        if(screen==7)Options();
        if(screen==11){branch=Branch.Public;selection.UnionWith(Catalog.Packs.Select(p=>p.Depot));Draw();Maps();}
        if(screen==12){operation=Operation.Watch;waitingSteam=true;ProgressView();ShowMeter(new(L.S("Steam загружает ARK"),L.S("По данным клиента Steam. Пауза и скорость загрузки настраиваются в Steam."),14557000000,44472702960,Network:14557000000,Speed:18874368,SecondsLeft:1584));}
    }
    void DragSurface(Canvas surface)
    {
        surface.MouseLeftButtonDown+=(_,e)=>{
            if(e.LeftButton!=MouseButtonState.Pressed||!IsVisible)return;
            for(var node=e.OriginalSource as DependencyObject;node!=null&&node!=surface;node=node is Visual?VisualTreeHelper.GetParent(node):LogicalTreeHelper.GetParent(node))
                if(node is System.Windows.Controls.Primitives.ButtonBase or TextBox or PasswordBox or ComboBox
                    or Slider or ScrollViewer or System.Windows.Controls.Primitives.Thumb)return;
            DragMove();
        };
    }
    void ChangePicture()=>SetPanorama();
    void Hero()
    {
        const double h=278;
        bool playable=home&&installed!=null&&(preview?installed.Flags==4:installed.Complete);
        var photo=view.Panel(0,58,W,h,Bg);photo.ClipToBounds=true;DragSurface(photo);
        photo.At(new Image{Source=HeroPicture,Stretch=Stretch.Fill},0,Jungle?-27:-19,W,W/3);
        photo.At(new Border{Background=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,0),
            GradientStops={new GradientStop(B("#DA061018").Color,0),new GradientStop(B("#85081219").Color,.213),new GradientStop(B("#0D091219").Color,.49),new GradientStop(B("#00091219").Color,1)}}},0,0,W,h);
        photo.At(new Border{Background=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(0,1),GradientStops={
            new GradientStop(B("#000D131B").Color,.63),new GradientStop(B("#4A0D131B").Color,.85),new GradientStop(B(Bg).Color,1)}}},0,0,W,h);
        Specks(photo);
        photo.T("ARK",34,11,331,100,Text,900,face:Heavy);
        photo.T("S U R V I V A L   E V O L V E D",42,132,359,17,"#F2F7F8",700);
        if(playable) {
            PlayButtons(photo);
        }else{
            var link=photo.Hit(L.S("Как это работает"),41,189,215,43,Help,"#A9111F29","#66577B84").Face();
            link.Icon("shield",14,10,23,Mint);
            link.T(L.S("Как это работает"),46,10,140,15,Text,600);
            link.Icon("next",183,12,18,Sub);
        }
        if(!Landing){
        var asc=photo.Hit("ARK Ascended",894,23,191,43,OpenAsa,"#E00C1A23","#855F8F9F").Face();
        asc.Icon("game",13,11,21,Mint);asc.T("ARK Ascended",43,10,120,15,Text,650);asc.Icon("next",161,12,18,Sub);
        }
        var change=photo.Hit(L.S("Сменить фон"),1003,205,82,37,ChangePicture,"#C40D161E","#62516A76");
        var face=change.Face();
        face.Icon("art",11,9,19,Text);
        face.Box(Jungle?51:39,16,18,5,Mint,2);
        face.Dot(Jungle?39:64,16,5,"#91A6AF");
        change.ToolTip=Jungle?L.S("Сменить фон на «Рассвет»"):L.S("Сменить фон на «Тираннозавр»");
    }
}
