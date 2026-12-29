using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static ArkLite.Ui;
namespace ArkLite;
internal sealed partial class Launcher
{
    void Installer()
    {
        var c=view;var cfg=Choice;
        c.T(L.S("Версия игры"),36,337,292,20,Text,650);
        Switch(c,36,378,302,"Pre-Aquatica",L.S("Основная"),branch==Branch.Public,
            b=>{branch=b?Branch.Public:Branch.PreAquatica;selection.RemoveWhere(id=>!Catalog.ById(id).Supports(branch));Draw();});
        c.T(branch==Branch.PreAquatica?L.S("Ветка preaquatica  ·  358.25"):L.S("Ветка public  ·  текущая версия"),38,433,306,14,Sub);
        c.T(L.S("Карты"),362,337,260,20,Text,650);
        var pick=c.Hit(L.S("Выбрать карты"),362,378,318,44,Maps,Card,Line);
        var maps=pick.Face();
        maps.Icon("maps",14,11,22,Mint);
        string chosen=selection.Count<=3?string.Join("  +  ",cfg.Items.Select(p=>p.Title)):L.S("The Island  +  ещё ")+(selection.Count-1);
        pick.ToolTip=string.Join(", ",cfg.Items.Select(p=>p.Title));
        maps.T(chosen,47,10,235,15,Text,600);
        maps.Icon("expand",283,11,22,Sub);
        var add=c.Hit(L.S("Изменить набор карт"),362,428,318,32,Maps).Face();
        add.Icon("add",0,7,17,Mint,2);
        add.T(selection.Count==1?L.S("Добавить карты"):L.S("Изменить набор карт"),23,5,288,14,Mint,600);
        c.Rule(36,474,644);
        ModeHeading(c,489);
        Modes(c,36,533,cfg);
        c.Rule(36,667,644);
        c.T(L.S("Способ загрузки"),36,690,264,20,Text,650);
        Switch(c,318,684,362,L.S("Через Steam"),L.S("Сразу сжимать"),staged,b=>{staged=b;Draw();});
        c.Para(staged?L.S("Каждый готовый файл проверяется и по возможности сжимается. Вход по QR-коду Steam Guard."):L.S("Steam установит игру целиком. Затем ARK Lite сожмёт её файлы."),37,742,646,45,14.5);
        Summary(cfg);
    }
    void Switch(Canvas c,double x,double y,double w,string first,string second,bool selected,Action<bool> set)
    {
        c.Box(x,y,w,44,"#111B25",10,Line);
        for(int i=0;i<2;i++) {
            bool current=i==1,active=selected==current;
            double width=(w-10)/2;
            var button=c.Hit(current?second:first,x+4+i*(width+2),y+4,width,36,()=>{if(!active)set(current);},active?"#20413F":"Transparent");
            button.Face().T(current?second:first,0,7,width,15,active?Mint:Sub,600,TextAlignment.Center);
        }
    }
    void ModeHeading(Canvas c,double y)
    {
        c.T(L.S("Режим сжатия"),36,y,310,21,Text,650);
        var ctl=c.Hit(L.S("Щадящий режим"),461,y-3,219,38,()=>{quiet=!quiet;SavePreferences();Draw();});
        var f=ctl.Face();
        f.Icon("leaf",8,9,19,quiet?Mint:Muted);
        f.T(L.S("Щадящий режим"),35,8,134,14,quiet?Mint:Sub,600);
        f.Toggle(173,8,quiet);
        ctl.ToolTip=L.S("Уменьшает нагрузку на диск и процессор. Обрабатывает по одному файлу. Установка может занять больше времени.");
    }
    void Modes(Canvas c,double x,double y,Selection config)
    {
        for(int i=0;i<4;i++){
            var m=Catalog.Modes[i];bool active=m==mode;
            double width=154;
            var btn=c.Hit(m.Label(),x+i*163,y,width,112,()=>{if(!active){mode=m;SavePreferences();Draw();}},active?"#123332":Card,active?Mint:Line);
            var card=btn.Face();
            card.T(m.Label(),12,12,108,16,active?Mint:Text,650);
            card.Mark(width-32,14,active,true);
            card.T("≈ "+Catalog.GiB((config with{Mode=m}).Estimate),11,43,width-15,18,Text,650);
            card.Icon(i==0?"fast":i==1?"balance":i==2?"max":"pulse",12,80,17,active?Mint:Muted);
            card.T(m==PackMode.Smart?L.S("По типу"):m.Algo(),35,78,width-42,12.5,active?"#92CEC3":Muted,600);
            btn.ToolTip=m switch{PackMode.Fast=>L.S("Быстрая распаковка при чтении. Занимает больше места."),
                PackMode.Smart=>L.S("XPRESS4K для небольших файлов, XPRESS8K для карт, LZX для крупных данных."),
                PackMode.Balanced=>L.S("Компромисс между размером и скоростью."),_=>L.S("Самый компактный режим. Установка обычно дольше, нагрузка на процессор может вырасти.")};
        }
    }
    static void Pair(Canvas c,string title,string value,double y,string color=Text)
    {
        c.T(title,24,y,198,15,Sub);
        c.T(value,211,y,135,15,color,600,TextAlignment.Right);
    }
    static void Bar(Canvas c,long raw,long projected)
    {
        const int x=24,y=108,w=322;
        double used=Math.Clamp(w*(double)projected/Math.Max(1,raw),4,w);
        c.Box(x,y,used,11,Mint,4);
        if(w-used<6)return;
        var hatch=new DrawingGroup();
        hatch.Children.Add(new GeometryDrawing(B("#274044"),null,new RectangleGeometry(new Rect(0,0,8,12))));
        hatch.Children.Add(new GeometryDrawing(null,new Pen(B("#39756F"),2.3),Geometry.Parse("M-2 2L3 -3 M-2 10L10 -2 M1 15L10 6")));
        hatch.ClipGeometry=new RectangleGeometry(new Rect(0,0,8,12));hatch.Freeze();
        var brush=new DrawingBrush(hatch){TileMode=TileMode.Tile,ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(0,0,8,12),
            ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,8,12)};
        brush.Freeze();
        c.Box(x+used+3,y,w-used-3,11,"Transparent",4).Background=brush;
    }
    static Canvas Right(Canvas c,long raw,long projected,string title,bool estimated)
    {
        var back=c.Box(714,325,370,445,Card,17,"#344654");
        var gradient=new LinearGradientBrush(B("#1B2B34").Color,B("#151F29").Color,90);
        gradient.GradientStops.Add(new GradientStop(B("#151F29").Color,.51));gradient.Freeze();back.Background=gradient;
        var r=c.Panel(714,325,370,445);
        r.T(title,24,17,322,15,Sub,600);
        long saved=Math.Max(0,raw-projected);
        int pct=raw>0?(int)Math.Round(saved*100d/raw):0;
        r.T((estimated?"≈ ":"")+Catalog.SimpleSize(projected),21,40,252,37,Text,700);
        if(pct>0){
            r.Box(267,53,79,31,"#204943",8);
            r.Icon("economy",275,59,18,Mint,2.15);
            r.T("−"+pct+"%",293,57,50,15,Mint,650,TextAlignment.Center);
        }
        Bar(r,raw,projected);
        r.T(L.S("Без сжатия ")+Catalog.SimpleSize(raw),24,132,155,14,Sub);
        r.T(L.S("Экономия ")+Catalog.SimpleSize(saved),169,132,177,14,Mint,600,TextAlignment.Right);
        r.Rule(24,169,322);
        return r;
    }
    long FreeSelected=>preview?exampleFree??245L*Storage.GiB:library?.Free??0;
    bool ResumeAvailable=>preview?exampleResume:library!=null&&File.Exists(library.Recipe);
    void Summary(Selection cfg)
    {
        var r=Right(view,cfg.Raw,cfg.Estimate,L.S("Прогноз после сжатия"),true);
        Pair(r,L.S("Скачать из Steam"),Catalog.GiB(cfg.Download),185);
        var free=FreeSelected;var resume=ResumeAvailable;
        var room=InstallRoom.For(cfg,staged,free,resume&&staged);
        if(!room.Resume&&installed==null)Pair(r,L.S("Для установки с запасом"),"≈ "+Catalog.GiB(room.Recommended),218,room.Gap>0?Gold:Text);
        else r.T(room.Resume?L.S("Готовые файлы проверим и пропустим."):L.S("Запас для обновления определит Steam."),24,218,322,14,Sub);
        r.T(L.S("Библиотека Steam"),24,260,300,14,Sub,600);
        var button=r.Hit(L.S("Выбрать библиотеку"),24,287,322,47,()=>Drives(),Bg,Line);
        button.ToolTip=library?.Root??L.S("Выбрать библиотеку Steam");
        var choose=button.Face();
        choose.Icon("disk",14,13,21,Sub);
        choose.T(library==null?L.S("Добавить диск"):L.F($"{library.Short}    ·    {Catalog.GiB(free)} свободно"),46,13,239,15,Text,500);
        choose.Icon("expand",287,13,21,Sub);
        string label=client==null?L.S("Установить Steam"):staged?resume?L.S("Продолжить загрузку"):L.S("Скачивать и сразу сжимать"):
            installed!=null?L.S("Настроить в Steam"):L.S("Установить через Steam");
        r.Action(label,24,354,322,52,StartChoice,staged?"qr":"download",true,fs:16);
        string caption=client==null?L.S("Нужен клиент Steam для Windows"):installed!=null&&staged?L.S("Только для новой установки"):
            room.Gap>0&&!resume&&installed==null?L.F($"До ориентира не хватает {DiskRoom.Missing(room.Gap)}"):staged?L.S("Экспериментальный режим  ·  QR"):L.S("Размер на диске может отличаться");
        r.T(caption,10,415,350,13,room.Gap>0||staged?Gold:Muted,400,TextAlignment.Center);
    }
    Selection InstalledSelection(Installed game)=>new(game.Branch??Branch.PreAquatica,mode,
        Catalog.Packs.Where(p=>game.Depots.ContainsKey(p.Depot)).Select(p=>p.Depot).ToArray());
    void MyGame()
    {
        var c=view;
        if(installed==null||(preview?installed.Flags!=4:!installed.Complete)){
            c.Icon("disk",531,367,58,Mint);
            c.T(installed==null?L.S("Игра пока не установлена"):L.S("Загрузки Steam"),0,447,W,28,Text,650,TextAlignment.Center);
            c.T(installed==null?L.S("Выбери версию, карты и способ загрузки."):L.S("Когда все файлы будут готовы, здесь появится кнопка запуска."),0,502,W,16,Sub,400,TextAlignment.Center);
            c.Action(installed==null?L.S("К установке"):L.S("Открыть загрузки"),421,568,278,52,()=>{if(installed!=null)SteamFiles.Open("steam://open/downloads");else{home=false;Draw();}},"arrow",true);
            if(installed is {} loading)c.Action(L.S("Место для обновлений"),421,630,278,44,()=>UpdateForEvolved(loading),"disk",false,true,Mint);
            c.Action(L.S("Проверить снова"),445,685,230,41,Reload,"refresh",false,true,Sub);
            return;
        }
        var state=installed;var cfg=InstalledSelection(state);
        string version=string.IsNullOrEmpty(state.Version)?L.F($"Сборка {state.Build}"):L.F($"Версия {state.Version}");
        c.T(L.S("ARK установлен"),36,331,297,23,Text,650);
        c.Action(L.S("Карты и версия"),358,330,177,39,()=>{home=false;staged=false;Draw();},"maps",false,true,Mint);
        c.Action(L.S("Обновить"),545,330,135,39,Reload,"refresh",false,true,Sub).ToolTip=L.S("Обновить сведения об игре  ·  F5");
        string extras=cfg.Items.Length>1?$"  +  {cfg.Items.Length-1} DLC":"";
        c.T($"{state.BranchId}   ·   {version}   ·   The Island{extras}",37,379,636,16,Mint,600);
        c.Icon("folder",37,418,18,Muted);
        c.T(state.Lib.Game,64,416,615,14,Sub).ToolTip=state.Lib.Game;
        c.Rule(36,459,644);
        ModeHeading(c,473);
        Modes(c,36,516,cfg);
        c.T(L.S("Оценки для всей игры. Режим применяется только к несжатым файлам."),36,640,645,14,Sub);
        c.Rule(36,681,644);
        var box=c.Hit(L.S("Сжимать после обновлений"),36,691,644,50,ToggleAuto).Face();
        box.Toggle(596,14,auto);
        box.T(L.S("Сжимать новые файлы после обновлений"),0,11,565,17,Text,600);
        c.T(L.S("Пока открыт ARK Lite. Сохранения, настройки и моды останутся как есть."),36,744,641,14,Sub);
        long? last=scan?.Used??LastFor(state);
        var measuredFolder=MeasuredFolder(state);
        var r=measuredFolder!=null?Right(c,measuredFolder.Plain,measuredFolder.Disk,L.S("На диске")+"  ·  "+measuredFolder.Utc.ToLocalTime().ToString("g",L.Culture),false):
            Right(c,state.Raw,last??cfg.Estimate,scan!=null?L.S("Размер по проверке файлов"):last!=null?L.S("Последнее измерение"):L.S("Прогноз после сжатия"),true);
        Pair(r,L.S("Дополнений с картами"),cfg.Items.Count(p=>p.Dlc!=0).ToString(),185);
        var space=r.Hit(L.S("Место для обновлений"),16,213,338,41,()=>UpdateForEvolved(state),Deep).Face();
        space.T(L.S("Место для обновлений"),9,10,183,14,Mint,600);
        space.T(state.Lib.Short+"  "+Catalog.SimpleSize(preview?FreeSelected:state.Lib.Free),194,10,112,14,Text,600,TextAlignment.Right);
        space.Icon("next",311,11,18,Mint);
        r.Rule(24,258,322);
        r.Para(scan==null?last!=null?L.S("После изменений в Steam проверь размер файлов повторно."):L.S("Анализ покажет текущее сжатие файлов и доступный объём для обработки."):
            L.F($"Проверено файлов — {scan.Files.Count:N0}. Доступно для сжатия {Catalog.Space(scan.Remaining(mode))}."),24,276,323,62,14);
        bool resume=Resuming(state);
        r.Action(resume?L.S("Продолжить сжатие"):scan==null?L.S("Проверить файлы"):L.S("Сжать файлы"),24,338,322,50,()=>{if(scan==null)Analyze(nextPack:resume);else ConfirmMaintenance(false);},scan==null?"scan":"max",true,fs:16);
        r.Action(L.S("Снять сжатие"),24,394,322,41,()=>{if(scan==null)Analyze(true);else ConfirmMaintenance(true);},"restore",false,true,Sub);
    }
}
