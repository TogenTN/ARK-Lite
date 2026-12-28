using System.Windows;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed partial class Launcher
{
    CrashHint? lastFailure;
    string? probedGame;
    bool probing,wasPlaying;
    bool UnreadCrash=>lastFailure?.Fresh(DateTime.UtcNow,settings.ReviewedCrash)==true;
    async void ProbeCrashes()
    {
        if(preview||probing||installed is not {Complete:true} game)return;
        if(SteamFiles.Running("ShooterGame")){wasPlaying=true;return;}
        if(!wasPlaying&&EqualRoot(probedGame,game.Lib.Game))return;
        probing=true;wasPlaying=false;
        try{
            string root=game.Lib.Game;
            var (found,map,log)=await Task.Run(()=>{
                DiskLog? existing=null;
                try{existing=DiskLog.Load(game.Lib);}
                catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or Win32Exception){}
                return (GameCrashes.Read(root,out _),LocalMap.Find(game),existing);
            });
            if(!IsLoaded||!EqualRoot(root,GameRoot))return;
            probedGame=root;
            bool old=UnreadCrash;
            bool changed=map!=lastMap||lastInventory?.Samples.FirstOrDefault()?.Utc!=log?.Samples.FirstOrDefault()?.Utc;
            lastInventory=log;
            lastFailure=found;lastMap=map;
            if((old!=UnreadCrash||changed)&&page==Deck.Game&&!details&&modal.Visibility!=Visibility.Visible&&current==null)Draw();
        }finally{probing=false;}
    }
    void ReviewCrash(CrashHint? hint)
    {
        lastFailure=hint;
        if(!UnreadCrash||hint==null)return;
        settings=settings with{ReviewedCrash=hint.Utc.Ticks};
        try{Save2();}catch(Exception e)when(e is IOException or UnauthorizedAccessException or Win32Exception or InvalidDataException){}
    }
    void Diagnostics()
    {
        if(Busy())return;
        if(preview){HealthView(new(6L<<30,45L<<30,[]),new(CrashKind.Display,DateTime.UtcNow.AddHours(-4)));return;}
        if(installed is not {Complete:true} game){NeedGame();return;}
        WorkTask(job=>{
            var crash=GameCrashes.Read(game.Lib.Game,out bool partial);
            var report=Readiness.Check(game.Lib.Game);
            job.Token.ThrowIfCancellationRequested();
            return Task.FromResult<Action>(()=>{ReviewCrash(crash);HealthView(report,crash,partial);});
        },false);
    }
    void BeforeGame(ulong[]? expected,Action go)
    {
        if(preview){go();return;}
        if(Busy())return;
        if(installed is not {Complete:true} game||game.Lib.IsTransferring){NeedGame();return;}
        void Proceed(){
            if(Busy())return;
            if(Installed.Read(game.Lib) is not {Complete:true} currentGame||currentGame.Mark!=game.Mark||game.Lib.IsTransferring){
                Info(L.S("Steam ещё не закончил"),L.S("Заверши установку и проверку файлов в Steam."));return;
            }
            go();
        }
        var state=Readiness.Check(game.Lib.Game,expected);
        if(!state.Warn){Proceed();return;}
        HealthView(state,null,false,()=>{Dismiss();Proceed();});
    }
    void HealthView(Readiness check,CrashHint? hint,bool incomplete=false,Action? anyway=null)
    {
        bool before=anyway!=null;
        void Close(){Dismiss();if(!before)Draw();}
        var c=Dialog(before?L.S("Перед запуском"):L.S("Диагностика"),738,before?505:643,Close);
        void LineItem(int i,string label,string value,bool issue,bool unknown=false){
            int top=83+58*i;
            c.Box(30,top,678,51,Card,10);
            c.Dot(49,top+21,9,unknown?Muted:issue?Gold:Mint);
            c.T(label,72,top+13,274,16,Text,600);
            c.T(value,346,top+13,341,16,issue?Gold:Sub,600,TextAlignment.Right);
        }
        string Bytes(long? value)=>value.HasValue?Catalog.SimpleSize(value.Value):L.S("Нет данных");
        LineItem(0,L.S("Свободно на диске"),Bytes(check.Disk),check.LowDisk,check.Disk==null);
        LineItem(1,L.S("Доступно памяти"),Bytes(check.Memory),check.LowRam,check.Memory==null);
        var missing=check.Missing;
        bool mods=missing is {Length:>0};
        string modInfo=missing==null?L.S("Нет данных"):mods?L.S("Не хватает модов")+"   ·   "+missing.Length:L.S("Нет пропусков");
        LineItem(2,L.S("Активные моды"),modInfo,mods,missing==null);
        if(before){
            List<string> tips=[];
            if(check.LowDisk)tips.Add(L.S("Освободи место для сохранений и обновлений."));
            if(check.LowRam)tips.Add(L.S("Мало памяти. Закрой лишние программы."));
            if(mods)tips.Add(L.S("Дождись установки модов в Steam.")+"  "+string.Join(", ",missing!.Take(3))+(missing!.Length>3?"…":""));
            c.Para(string.Join("\n",tips),32,277,672,130,16,Text);
            c.Action(L.S("Отмена"),30,424,145,51,Close);
            if(mods)c.Action(L.S("Открыть моды"),187,424,221,51,()=>ModsPage(),"package");
            c.Action(L.S("Всё равно запустить"),424,424,284,51,anyway!,"play",true);
            return;
        }
        c.Rule(30,276,678);
        if(hint!=null){
            var (title,advice)=hint.Explain();
            c.T(L.S("Последний вылет")+"   ·   "+hint.Utc.ToLocalTime().ToString("g",L.Culture),31,299,673,16,Sub,550);
            c.T(title,30,337,678,22,Text,650);
            c.Para(advice,31,386,672,110,16,Text);
        }else{
            c.T(incomplete?L.S("Часть журналов недоступна"):L.S("В свежих журналах вылетов не найдено"),31,321,670,20,Text,650);
            if(mods)c.Para(L.S("Не хватает модов")+"   ·   "+string.Join(", ",missing!.Take(8)),31,386,672,98,16,Gold);
            else if(check.LowDisk||check.LowRam)c.Para(L.S("Освободи место для сохранений и обновлений.")+" "+L.S("Закрой лишние программы и попробуй снова."),31,386,672,98);
        }
        c.Para(L.S("Журналы проверяются на этом ПК. Подсказка о причине вылета может быть неточной."),31,489,670,57,14,Sub);
        if(mods||hint?.Kind==CrashKind.Mod)c.Action(L.S("Открыть моды"),30,561,233,52,()=>ModsPage(),"package");
        else if(hint?.Kind is CrashKind.Display or CrashKind.VideoMemory)c.Action(L.S("Графика и FPS"),30,561,233,52,Graphics,"monitor");
        else if(check.LowDisk||hint?.Kind==CrashKind.Storage)c.Action(L.S("Анализ диска"),30,561,233,52,DiskTool,"disk");
        c.Action(L.S("Готово"),471,561,237,52,Close,"check",true);
    }
}
