using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static ArkLite.Ui;

namespace ArkLite;

internal sealed partial class Launcher
{
    long deskRequest;
    bool loadingDesk;
    bool deskRecover,deskScanFailed,deskTransfer;
    bool DeskUpdate(AsaInstall game)=>!deskTransfer&&!deskRecover&&(AsaNew(game)||game.CanPlan&&!game.Ready);
    bool TryPlayFromHome()
    {
        if(preview||Busy())return false;
        // Ready installations need no catalog or package scan just to play.
        // Keep the full launch checks and every automatic update prompt.
        Refresh();
        if(deskRecover||deskTransfer||deskError||deskGame is not {Ready:true} game||
            AsaFor(game)||game.PlanLaunch() is not {Step:AsaPlayStep.Play,SteamUri:{} uri})return false;
        SteamFiles.Open(uri);return true;
    }
    void RefreshDesk()
    {
        bool recovery=false;
        try{
            recovery=libraries.Any(l=>Delta.PatchLedger.Pending(l.For(AsaInstall.Id)));
            SetDesk(AsaInstall.Find(libraries),recovery);
        }
        catch(Exception e)when(LocalError(e)||e is FormatException){SetDesk(null,recovery,true);}
    }
    void SetDesk(AsaInstall? game,bool recovery=false,bool failed=false)
    {
        bool transfer=!preview&&game!=null&&game.Lib.IsTransferring;
        if(deskTransfer!=transfer||deskGame?.Mark!=game?.Mark||deskGame?.Lib!=game?.Lib||deskGame?.Present!=game?.Present||
            deskRecover!=recovery||deskError!=failed)InvalidateDesk();
        deskGame=game;deskRecover=recovery;deskTransfer=transfer;deskError=failed;
    }
    void InvalidateDesk()
    {
        deskRequest++;deskList=null;loadingDesk=false;asaMeasured=null;deskScanFailed=false;
    }
    // The homepage never authorizes a write. Commands always re-read the current installation.
    async void FillDashboard()
    {
        if(!AsaLanding||SmallHome||deskGame is not {Ready:true} game||preview||
           client==null||deskList!=null||loadingDesk||deskTransfer||deskError||deskRecover||deskScanFailed||current!=null)return;
        var ticket=++deskRequest;
        string root=client;
        loadingDesk=true;
        try{
            var snapshot=await Task.Run(()=>AsaFiles.Inspect(AsaCompare.Scan(game,root,default),default));
            if(ticket!=deskRequest||asaClosed)return;
            deskList=snapshot;
        }catch(Exception){if(ticket==deskRequest)deskScanFailed=true;}
        finally{if(ticket==deskRequest)loadingDesk=false;}
        if(ticket==deskRequest&&AsaLanding&&!SmallHome&&current==null&&!asaClosed){
            if(modal.Visibility==Visibility.Visible)refreshAfterDialog=true;
            else Draw();
        }
    }
    void WithAscended(Action<AsaList> show)=>OpenAsaSection(false,show);
    void DrawAscended()
    {
        if(deskGame==null||deskRecover){
            var setup=view.Sheet(36,407,1048,331);
            setup.Scene(2,14,14,415,303,11);
            setup.T(deskRecover?L.S("Восстановление"):deskError?L.S("Библиотека Steam"):L.S("Установка"),462,48,543,27,Text,700);
            setup.Para(deskRecover?L.S("Сначала заверши обновление Ascended или верни прежнюю версию."):
                deskError?L.S("Не найдена игра или папка с данными. Проверь библиотеку и загрузки Steam."):
                L.S("Выбери карты и библиотеку Steam. ARK Lite скачает игру и сожмёт подходящие файлы."),464,104,537,93,17);
            if(deskRecover){
                setup.Para(L.S("До завершения не открывай игру и Steam. Выйди из клиента на ПК, если он уже запущен."),464,209,533,96,16,Gold);
            }else{
                if(deskError)setup.Action(L.S("Открыть в Steam"),462,220,286,56,()=>{if(!preview)OpenSteamAsa();},"external",false,fs:16);
                else setup.Action(L.S("Проверить снова"),462,220,286,56,Reload,"refresh",false,fs:16);
                setup.Action(L.S("Как это работает"),758,220,259,56,SteamSignInHelp,"info",false,true,Sub);
            }
        }else{
            StudioTile(0,9,"rack",L.S("Локальный сервер"),L.S("Выбери карту и рейты, запусти сервер и пригласи друга."),()=>WithAscended(AsaHost));
            StudioTile(1,0,"save",L.S("Сохранения"),L.S("Создать копию или вернуть мир"),()=>WithAscended(x=>AsaSaves(x)));
            StudioTile(2,6,"package",L.S("Моды"),L.S("Посмотри моды CurseForge и выбери набор для сервера."),()=>WithAscended(x=>AsaMods(x)));
            var game=deskGame;
            bool newPatch=DeskUpdate(game);
            bool pack=game.Ready&&!deskTransfer&&!newPatch;
            long saved=deskList?.Saved??0;
            DiskPanel(true,asaMeasured?.Plain??game.Size,asaMeasured?.OnDisk??Math.Max(0,game.Size-saved),
                asaMeasured!=null?L.S("На диске"):L.S("Размер по Steam"),deskList!=null||asaMeasured!=null,
                pack?L.S("Сжатие и восстановление"):L.S("Хватит ли места?"),
                ()=>WithAscended(pack?AsaPacking:UpdateForAsa),L.S("Карты"),()=>WithAscended(AsaMaps),
                newPatch?L.S("Автообновление"):L.S("Обновления"),newPatch?()=>AsaOptions(Dismiss):OpenAsaUpdates,
                "",OpenAsa,!pack);
        }
        SteamNotice();
        FillDashboard();
    }
    void DrawEvolved(Installed game)
    {
        StudioTile(0,0,"rack",L.S("Мой сервер"),L.S("Выбери карту и рейты, запусти сервер и пригласи друга."),()=>Go(Deck.Host));
        StudioTile(1,6,"people",L.S("К другу"),L.S("Введи код друга, приглашение или адрес сервера."),()=>Go(Deck.Friends));
        if(!folded){
            friendBeacon=view.Dot(699,425,10,Mint);
            friendBeacon.IsHitTestVisible=false;PaintBeacon();
        }
        StudioTile(2,4,"package",L.S("Моды Steam"),L.S("Поиск, наборы и порядок загрузки модов"),()=>ModsPage());
        var cfg=InstalledSelection(game);
        var last=scan?.Used??LastFor(game);
        var folder=MeasuredFolder(game);
        long raw=folder?.Plain??game.Raw,used=folder?.Disk??last??cfg.Estimate;
        string stamp=folder!=null?L.S("На диске"):last.HasValue?L.S("Игра по последней проверке"):L.S("Прогноз после сжатия");
        void Pack(){
            if(Busy())return;
            if(scan==null)Analyze(nextPack:true);else ConfirmMaintenance(false);
        }
        DiskPanel(false,raw,used,stamp,folder!=null,
            folded?L.S("Показать прогресс"):Resuming(game)?L.S("Продолжить сжатие"):L.S("Проверить и сжать"),Pack,
            L.S("Измерить папку"),()=>MeasureFolder(game),L.S("Место для обновлений"),()=>UpdateForEvolved(game),
            L.S("Все параметры"),Details);
        SteamNotice();
    }
    void DiskPanel(bool asa,long total,long disk,string label,bool exact,string primary,Action confirm,
        string measure,Action inspect,string more,Action open,string options,Action expand,bool planSpace=false)
    {
        var card=view.Sheet(36,562,1048,178);
        long saved=Math.Max(0,total-disk);
        double percent=total<=0?0:Math.Clamp(saved*100d/total,0,100);
        bool known=!asa||exact;
        const double r=50,cx=84,cy=89;
        var ring=new DrawingGroup();
        ring.Children.Add(new GeometryDrawing(null,new Pen(B(Line),11),new EllipseGeometry(new Point(cx,cy),r,r)));
        if(known&&percent>0){
            var arc=new StreamGeometry();
            using(var g=arc.Open()){
                g.BeginFigure(new Point(cx,cy-r),false,false);
                double angle=Math.Min(percent,99.999)*Math.PI*.02;
                g.ArcTo(new Point(cx+r*Math.Sin(angle),cy-r*Math.Cos(angle)),new Size(r,r),0,angle>Math.PI,
                    SweepDirection.Clockwise,true,false);
            }
            ring.Children.Add(new GeometryDrawing(null,new Pen(B(Mint),11){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},arc));
        }
        ring.Freeze();
        var layer=new DrawingBrush(ring){Viewbox=new Rect(0,0,166,178),ViewboxUnits=BrushMappingMode.Absolute};layer.Freeze();
        card.At(new Border{Background=layer,IsHitTestVisible=false},0,0,166,178);
        if(known)card.T((percent is >0 and <.1?"<"+.1.ToString("0.0",L.Culture):percent.ToString("0.#",L.Culture))+"%",41,73,86,22,Text,700,TextAlignment.Center);
        else card.Icon("disk",cx-18,cy-18,36,Sub);
        bool measureNow=asa&&deskGame is {Ready:true}&&!deskTransfer&&!folded;
        card.T(label,165,measureNow?15:28,313,17,Sub,550);
        card.T((asa||exact?"":"≈ ")+Catalog.SimpleSize(asa&&asaMeasured==null?total:disk),163,measureNow?41:56,309,31,Text,700);
        string detail=L.S("Проверка");
        if(known)detail=L.S("Экономия ")+Catalog.SimpleSize(saved);
        else if(deskError||deskScanFailed)detail=L.S("Проверь состояние игры в Steam.");
        else if(planSpace&&deskGame is {} planning){
            long free=preview?978_000_000_000:planning.Lib.Free;
            detail=L.S("Свободно на диске")+"   ·   "+(free>0?Catalog.SimpleSize(free):L.S("Нет данных"));
        }
        card.T(detail,165,measureNow?89:110,310,17,Mint,600);
        if(measureNow&&deskGame is {} installedGame){
            var action=card.Hit(L.S("Измерить папку"),155,119,299,40,()=>MeasureAsa(installedGame)).Face();
            action.Icon("scan",10,11,18,Sub);
            action.T(L.S("Измерить папку"),36,8,257,17,Sub,550);
        }
        card.Box(485,28,1,122,Line,0);
        void Side(string title,string icon,int y,Action click,string color=Sub){
            var cell=card.Hit(title,503,y,220,44,click).Face();
            cell.Icon(icon,10,12,20,color);cell.T(title,42,9,173,17,color,550);
        }
        Side(measure,asa?"maps":"scan",24,inspect);
        Side(L.S("История"),"clock",67,ActivityView);
        Side(asa?L.S("Диагностика"):options,asa?"pulse":"balance",110,asa?LaunchHealth:expand);
        card.Action(primary,735,33,286,57,confirm,folded?"pulse":planSpace?"disk":"max",true,fs:17);
        card.Action(more,735,102,286,44,open,asa?"refresh":"disk",false,true,Sub,17);
    }
}
