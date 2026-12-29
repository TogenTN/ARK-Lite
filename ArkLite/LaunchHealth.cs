using System.Windows;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed record AsaHealth(AsaPlayStep Step,Readiness Resources,CrashHint? Crash,bool Partial,bool Files,bool Steam)
{
    internal static AsaHealth Inspect(AsaInstall game)
    {
        var status=game.PlanLaunch().Step;
        var resources=Readiness.Check(game.Root,[]);
        var crash=GameCrashes.Read(game.Root,out bool partial);
        bool files=game.Present&&File.Exists(Path.Combine(game.Root,"ShooterGame","Binaries","Win64","ArkAscended.exe"))&&Directory.Exists(game.Paks);
        return new(status,resources,crash,partial,files,GameActivity.Read().Steam);
    }
    internal bool Recover=>Step is AsaPlayStep.RecoverPatch or AsaPlayStep.RecoverWorld;
    internal bool NeedsUpdate=>Step is AsaPlayStep.Updates or AsaPlayStep.Downloads;
    internal string State=>Step switch{
        AsaPlayStep.RecoverPatch or AsaPlayStep.RecoverWorld=>L.S("Восстановление"),
        AsaPlayStep.Updates=>L.S("Доступно обновление"),
        AsaPlayStep.Downloads=>L.S("Загрузки Steam"),
        AsaPlayStep.Running=>L.S("ARK уже работает"),
        AsaPlayStep.Play=>L.S("Установлено"),
        _=>L.S("Проверь состояние игры в Steam.")
    };
    internal (string,string) Hint()
    {
        if(Recover)return(State,L.S("Сначала закончи восстановление в ARK Lite. Пока не запускай Steam и игру."));
        if(!Files)return(L.S("Проверь установку Ascended в Steam."),L.S("Не найдена игра или папка с данными. Проверь библиотеку и загрузки Steam."));
        if(NeedsUpdate)return(State,Step==AsaPlayStep.Downloads?L.S("Заверши установку и проверку файлов в Steam."):
            L.S("Открой раздел обновлений перед запуском игры."));
        if(Resources.LowDisk)return(L.S("Место для обновлений"),L.S("Освободи место для сохранений и обновлений."));
        if(Resources.LowRam)return(L.S("Доступно памяти"),L.S("Мало памяти. Закрой лишние программы."));
        if(Crash is {} hint&&hint.Fresh(DateTime.UtcNow,0)){
            var problem=hint.Explain();
            return(problem.Title,hint.Kind==CrashKind.Mod?L.S("Сверь моды в игре со списком сервера. Перед изменениями сделай копию мира."):problem.Advice);
        }
        return (Partial?L.S("Нет данных"):L.S("Проверка завершена"),
            L.S("Можно дополнительно сверить файлы игры с данными Steam. Это займёт время."));
    }
}
internal sealed partial class Launcher
{
    void LaunchHealth()
    {
        if(!AsaLanding){Diagnostics();return;}
        if(Busy())return;
        if(preview){ShowHealthAsa(new(AsaPlayStep.Play,new(10L<<30,70L<<30,[]),new(CrashKind.VideoMemory,DateTime.UtcNow.AddMinutes(-45)),false,true,true));return;}
        if(deskGame is not {} game){
            Info(L.S("Диагностика"),L.S("Не найдена игра или папка с данными. Проверь библиотеку и загрузки Steam."),OpenAsa,L.S("Проверить снова"));return;
        }
        ReadPanel(job=>{
            var report=AsaHealth.Inspect(game);
            job.Token.ThrowIfCancellationRequested();
            return Task.FromResult<Action>(()=>ShowHealthAsa(report));
        });
    }
    void ShowHealthAsa(AsaHealth report)
    {
        var c=Dialog(L.S("Диагностика")+"   ·   Ascended",762,645);
        void LineItem(int index,string name,string value,bool warn=false,bool neutral=false){
            int y=77+54*index;
            c.Box(30,y,702,48,Card,9);
            c.Dot(49,y+20,8,warn?Gold:neutral?Muted:Mint);
            c.T(name,73,y+12,240,16,Text,600);
            c.T(value,316,y+12,394,16,warn?Gold:Sub,550,TextAlignment.Right);
        }
        string Size(long? value)=>value.HasValue?Catalog.SimpleSize(value.Value):L.S("Нет данных");
        var resources=report.Resources;
        LineItem(0,L.S("Состояние Steam"),report.Steam?L.S("Запущен"):L.S("Закрыт"),false,true);
        LineItem(1,L.S("Установка"),report.State,report.Recover||report.NeedsUpdate||report.Step==AsaPlayStep.Refresh);
        LineItem(2,"ArkAscended.exe  ·  Paks",report.Files?L.S("На месте"):L.S("Нет данных"),!report.Files);
        LineItem(3,L.S("Доступно памяти"),Size(resources.Memory),resources.LowRam,resources.Memory==null);
        LineItem(4,L.S("Свободно на диске"),Size(resources.Disk),resources.LowDisk,resources.Disk==null);
        var (title,advice)=report.Hint();
        c.T(title,31,370,690,19,Text,650);
        c.Para(advice,31,411,696,116,16,Sub);
        c.Rule(30,541,701);
        c.Action(report.Recover?L.S("Восстановление"):report.NeedsUpdate?L.S("Обновления"):L.S("Проверить файлы"),30,563,309,50,()=>{
            if(report.Recover)WithAscended(x=>AsaPlay(x));
            else if(report.NeedsUpdate)OpenAsaUpdates();
            else WithAscended(x=>AsaCheckFiles(x,LaunchHealth));
        },"scan");
        c.Action(L.S("Готово"),531,563,201,50,Dismiss,"check",true);
    }
}
