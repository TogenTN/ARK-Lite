using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using static ArkLite.Ui;

namespace ArkLite;

internal sealed partial class Launcher
{
    const double ShortHeight=430;
    bool Landing=>page==Deck.Game&&!details;
    bool AsaLanding=>Landing&&style.Ascended;
    bool SmallHome=>Landing&&style.Compact;
    bool holdFrame;
    bool SmallFrame=>SmallHome&&!holdFrame&&modal.Visibility!=Visibility.Visible;
    Border? outerRim;
    AsaInstall? deskGame;
    AsaList? deskList;
    bool deskError;
    BitmapImage? sunrise,island;
    BitmapImage Panorama(bool jungle)=>jungle?island??=Banner(true):sunrise??=Banner(false);
    bool Jungle=>style.Island(AsaLanding,classic);
    void SwitchEdition(bool asa)
    {
        if(current!=null&&!folded)return;
        if(!preview)Refresh();
        if(style.Ascended!=asa)ChooseStyle(style with{Ascended=asa});
        page=Deck.Game;details=false;home=installed!=null;
        if(preview&&asa){deskList=DemoAsa();deskGame=deskList.Game;}
        Draw();
    }
    void ToggleSmall()
    {
        ChooseStyle(style with{Compact=!style.Compact});
        Draw();
    }
    void FitStudio()
    {
        double height=SmallFrame?ShortHeight:H;
        if(Page.Height==height)return;
        Page.Height=height;view.Height=height;
        if(outerRim!=null)outerRim.Height=height;
        if(preview)return;
        Rect fallback=SystemParameters.WorkArea;
        var area=IsLoaded?StudioBounds.Area(this,fallback):fallback;
        double ratio=Math.Min(SmallFrame?.80:1,Math.Min((area.Width-30)/W,(area.Height-32)/height));
        double x=Left+Width/2,y=Top+Height/2;
        Width=W*ratio;Height=height*ratio;
        if(IsLoaded&&WindowState==WindowState.Normal&&double.IsFinite(x)&&double.IsFinite(y)){
            // Do not move a window on a secondary monitor back to the primary.
            var bounds=area;
            Left=Math.Clamp(x-Width/2,bounds.Left,Math.Max(bounds.Left,bounds.Right-Width));
            Top=Math.Clamp(y-Height/2,bounds.Top,Math.Max(bounds.Top,bounds.Bottom-Height));
        }
    }
    void SetPanorama()
    {
        ChooseStyle(style.Picture(AsaLanding,!Jungle));
        Draw();
    }
    void StudioTabs(Canvas bar)
    {
        void Edition(bool asa,double left){
            bool active=style.Ascended==asa;
            string name=asa?"Ascended":"Evolved";
            var btn=bar.Hit("ARK "+name,left,9,133,40,()=>SwitchEdition(asa),active?Deep:"Transparent");
            var cell=btn.Face();
            if(active)cell.Dot(19,17,7,Mint);
            cell.T(name,active?31:0,8,active?94:133,16,active?Mint:Sub,650,TextAlignment.Center);
            btn.Hint("ARK: Survival "+name+"\n"+L.S("Переключает игру в лаунчере без запуска."));
            System.Windows.Automation.AutomationProperties.SetItemStatus(btn,active?L.S("Вкл."):L.S("Выкл."));
        }
        bar.Box(234,6,275,46,"#101B25",12,Line);
        Edition(false,237);Edition(true,373);
        if(!SmallHome){
            bar.Action(L.S("Новости"),516,7,112,44,ShowNews,"news",false,true,Sub,16);
            bar.Action(L.S("Инструменты"),632,7,145,44,()=>{if(style.Ascended)OpenAsa();else Go(Deck.Tools);},"grid",false,true,Sub,16).Hint(AsaLanding?L.S("Карты, обновления, моды и сервер Ascended."):L.S("Настрой графику, освободи место или сохрани копию мира."));
        }
    }
    void StudioBanner()
    {
        bool asa=AsaLanding,small=SmallHome;
        bool aseReady=home&&installed!=null&&(preview?installed.Flags==4:installed.Complete);
        bool update=asa&&deskGame!=null&&DeskUpdate(deskGame);
        bool canPlay=asa?deskGame?.Ready==true&&!deskRecover&&!deskTransfer&&!deskError&&!update:aseReady;
        bool missing=asa?deskGame==null:installed==null;
        double height=small?ShortHeight-58:350;
        var scene=view.Panel(0,58,W,height,Bg);scene.ClipToBounds=true;DragSurface(scene);
        scene.At(new Image{Source=Panorama(Jungle),Stretch=Stretch.UniformToFill},0,0,W,height);
        void Shade(LinearGradientBrush br){
            br.Freeze();scene.At(new Border{Background=br,IsHitTestVisible=false},0,0,W,height);
        }
        Shade(new(){StartPoint=new(0,0),EndPoint=new(1,0),GradientStops={
            new(B("#F207111B").Color,0),new(B("#A409131D").Color,.27),new(B("#1306111D").Color,.57),new(Colors.Transparent,1)}});
        Shade(new(){StartPoint=new(0,0),EndPoint=new(0,1),GradientStops={
            new(B("#18091219").Color,0),new(Colors.Transparent,.50),new(B("#44091321").Color,.76),new(B(Bg).Color,1)}});
        Specks(scene);
        if(!small){
            var art=scene.Hit(L.S("Сменить фон"),1034,22,48,40,SetPanorama,"#B109141E","#477B8D9D");
            art.Face().Icon("art",13,9,22,Text);
        }
        string edition=asa?"S U R V I V A L    A S C E N D E D":"S U R V I V A L    E V O L V E D";
        scene.T("ARK",34,small?1:0,370,115,Text,900,face:Heavy);
        scene.T(edition,44,146,406,18,Text,700);
        string status=missing?L.S("Игра пока не установлена"):
            asa?update?L.S("Доступно обновление"):deskTransfer||!deskGame!.Ready?L.S("Загрузки Steam"):L.F($"Сборка {deskGame.Build}"):
            !aseReady?L.S("Загрузки Steam"):installed!.Version.Length>0?L.F($"Версия {installed.Version}"):installed.Branch?.Label()??installed.BranchId;
        if(asa&&deskError)status=L.S("Проверь установку Ascended в Steam.");
        if(asa&&deskRecover)status=L.S("Обновление Ascended прервано");
        scene.Dot(46,204,8,canPlay?Mint:Gold);
        var state=scene.T(canPlay?L.S("Готово к игре"):status,65,194,479,18,canPlay?Mint:"#DBE6EB",600);
        if(canPlay)state.Hint(status);
        if(!asa&&aseReady&&!small){
            if(UnreadCrash)scene.Action(L.S("Почему вылетела игра?"),460,244,322,48,Diagnostics,"info",false,true,Gold);
            var buttons=scene.Panel(3,57,465,278);
            PlayButtons(buttons,true);
        }else{
            string label=canPlay?L.S("Играть"):asa&&deskRecover?L.S("Восстановление"):
                asa&&deskError?L.S("Проверить снова"):asa&&missing?L.S("К установке"):
                update?L.S("Обновления"):L.S("Открыть загрузки");
            if(!asa&&missing)label=small?L.S("К установке"):L.S("Как это работает");
            void Start(){
                if(asa){
                    if(deskRecover){OpenAsa();return;}
                    if(deskError){Reload();return;}
                    if(update){OpenAsaUpdates();return;}
                    if(canPlay&&TryPlayFromHome())return;
                    WithAscended(x=>{Dismiss();AsaPlay(x);});return;
                }
                if(canPlay)LaunchGame();
                else if(missing){if(small)ToggleSmall();else Help();}
                else if(!preview)SteamFiles.Open("steam://open/downloads");
            }
            scene.Action(label,43,small?252:243,small?302:220,small?76:55,Start,
                canPlay?"play":asa&&deskRecover?"restore":asa&&deskError?"refresh":!asa&&missing&&!small?"shield":"download",true,fs:small?25:18);
            if(asa&&!missing&&!small&&!deskRecover)scene.Action(L.S("Папка игры"),276,243,169,55,()=>{if(!preview&&deskGame!=null)Reveal(deskGame.Root);},"folder");
        }
        if(small)return;
        if(asa&&!deskRecover&&!deskError){
            scene.Action(L.S("Открыть в Steam"),845,254,236,48,()=>{if(!preview)OpenSteamAsa();},"external",false,true,Text);
        }else if(!asa&&aseReady){
            scene.Action(L.S("Карты и версия"),865,254,216,48,()=>Go(Deck.Game,false,true),"maps",false,true,Text);
        }
    }

    void StudioTile(int column,int biome,string icon,string title,string caption,Action open)
    {
        const int w=340,h=145;
        var card=view.Hit(title,36+354*column,397,w,h,open,Card,Line).Hint(caption);
        var face=card.Face();
        face.Scene(biome,1,1,w-2,h-2,10);
        face.Box(1,1,w-2,h-2,"Transparent",10).Background=new LinearGradientBrush{
            StartPoint=new(0,0),EndPoint=new(0,1),GradientStops={new(B("#1504131F").Color,0),new(B("#5207111A").Color,.43),new(B("#F607111B").Color,1)}};
        face.Box(18,16,42,41,"#D50B1722",11);
        face.Icon(icon,27,24,24,Mint);
        face.T(title,19,89,268,23,Text,700);
        face.Icon("arrow",296,95,24,Text);
    }
}
