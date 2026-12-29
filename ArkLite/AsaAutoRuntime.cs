using System.Windows;
using System.Windows.Controls;
using ArkLite.Delta;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed partial class Launcher
{
    readonly AsaSchedule asaSchedule=new();
    AsaConsent? asaChoice;
    AsaReportState asaReport=AsaReportState.Off;
    AsaReminder? asaReminder;
    Action? asaPassive;
    CancellationTokenSource? asaCheck;
    bool asaClosed,asaInvalid,asaUnread;
    DateTimeOffset? asaChecked;
    string? asaNotified;
    void InitAsaWatch()
    {
        if(preview)return;
        asaReminder=new(this,RestoreLauncher,TrayMenu);
        ConnectDesktop();
        ReadAsaChoice();
        watch.Tick+=PulseAsa;
        ContentRendered+=First;
        void First(object? sender,EventArgs args){
            ContentRendered-=First;
            PulseAsa(sender,args);
        }
        Closed+=(_,_)=>{
            asaClosed=true;
            watch.Tick-=PulseAsa;
            StopAsaProbe();
            asaReminder?.Dispose();
        };
    }
    void StopAsaProbe()
    {
        var check=asaCheck;asaCheck=null;
        check?.Cancel();
        asaSchedule.Disarm();
    }
    void ReadAsaChoice()
    {
        if(preview)return;
        StopAsaProbe();
        asaInvalid=false;
        try{asaChoice=AsaVault.Default.Load();}
        catch(Exception){asaChoice=null;asaInvalid=true;}
        asaReport=new(asaInvalid?AsaPhase.NeedsSetup:asaChoice?.Enabled!=true?AsaPhase.Off:
            asaChoice.Paused?AsaPhase.Paused:AsaPhase.Waiting);
        asaChecked=null;asaNotified=null;asaUnread=asaInvalid||asaChoice?.Paused==true;
        asaSchedule.Reset();
        asaReminder?.Clear();Brand();
    }
    bool AsaFor(AsaInstall game)=>asaChoice?.Enabled==true&&
        string.Equals(game.Lib.Root,asaChoice.Root,StringComparison.OrdinalIgnoreCase);
    bool AsaNew(AsaInstall game)=>AsaFor(game)&&asaReport.HasUpdate&&
        asaReport.Target is {} target&&PatchIndex.Available(target,game);
    void MarkAsaSeen()
    {
        if(!asaUnread||!preview&&(!IsActive||WindowState==WindowState.Minimized))return;
        asaUnread=false;asaReminder?.Clear();Brand();
    }
    bool AsaBadge(Canvas slot)
    {
        if(!asaUnread)return false;
        bool success=asaReport.Phase==AsaPhase.Applied;
        string label=success?L.S("ASA обновлена"):asaReport.HasUpdate?L.S("Патч ASA"):L.S("Обновления ASA");
        var b=slot.Hit(label,13,8,192,42,ShowAsaNotice,Deep,Line);
        var f=b.Face();
        f.Icon(success?"check":"download",11,11,20,success?Mint:Gold);
        f.T(label,40,10,142,14,Text,650);
        b.ToolTip=AsaStatus(asaReport);
        return true;
    }
    void ShowAsaNotice()
    {
        if(asaClosed)return;
        if(!preview){
            RestoreLauncher();
        }
        if(current!=null||folded||modal.Visibility==Visibility.Visible&&asaPassive==null)return;
        MarkAsaSeen();
        if(asaReport.Phase==AsaPhase.Recovery)OpenAsa();
        else if(asaReport.Phase==AsaPhase.Available)OpenAsaUpdates();
        else AsaOptions(Dismiss);
    }
    void ReportAsa(AsaReportState report,bool notify=true)
    {
        if(asaClosed)return;
        asaReport=report;
        var now=DateTimeOffset.UtcNow;
        asaSchedule.Complete(report.Phase,now,triedSignIn:report.Phase==AsaPhase.Offline&&report.Target!=null);
        if(report.Phase is AsaPhase.Current or AsaPhase.Ready or AsaPhase.CloseSteam or
            AsaPhase.Available or AsaPhase.Applied or AsaPhase.Insufficient or AsaPhase.OverLimit)asaChecked=now;
        if(report.Phase==AsaPhase.Current){
            asaUnread=false;asaNotified=null;asaReminder?.Clear();
        }else if(notify&&(report.NeedsAttention||report.Phase is AsaPhase.Applied or AsaPhase.Ready or AsaPhase.Paused)){
            string id=report.Phase+"/"+report.Target?.Build+"/"+string.Join(",",report.Target?.Depots.Select(p=>p.Gid)??[]);
            if(asaNotified!=id){
                asaNotified=id;asaUnread=true;
                if(style.NotifyGames)asaReminder?.Post("ARK Lite · Ascended",AsaStatus(report),ShowAsaNotice);
            }
        }
        Brand();
        if(current==null&&!folded){
            if(asaPassive!=null)asaPassive();
            else if(AsaLanding&&modal.Visibility!=Visibility.Visible)Draw();
        }
    }
    async void PulseAsa(object? sender,EventArgs args)
    {
        if(preview||asaClosed||exitAfter||current!=null||folded||asaCheck!=null||
           asaChoice is not {Enabled:true,Paused:false} choice)return;
        try{
            var now=DateTimeOffset.UtcNow;
            var active=GameActivity.Read();
            switch(asaSchedule.Decide(now,asaReport,active.Steam,active.Ascended,modal.Visibility==Visibility.Visible&&asaPassive==null)){
                case AsaTick.Idle:return;
                case AsaTick.WaitForGame:ReportAsa(new(AsaPhase.Playing));return;
                case AsaTick.WaitForSteam:ReportAsa(new(AsaPhase.CloseSteam,asaReport.Target));return;
                case AsaTick.Install:StartAsaPatch(choice,asaReport.Target!);return;
            }
            if(AsaVault.Default.Load()!=choice){ReadAsaChoice();return;}
            using var stop=new CancellationTokenSource();
            asaCheck=stop;
            AsaReportState result;
            try{
                result=await Task.Run(()=>AsaAutomatic.Probe(choice,SteamFiles.Libraries(SteamFiles.Root()),
                    AsaInstall.Active,()=>SteamFiles.Running("steam"),AsaAutomatic.CheckPublic,stop.Token));
            }catch(Exception)when(stop.IsCancellationRequested){return;}
            catch(Exception){result=new(AsaPhase.NeedsSetup);}
            finally{if(asaCheck==stop)asaCheck=null;}
            if(asaClosed||exitAfter||stop.IsCancellationRequested||asaChoice!=choice)return;
            if(current!=null||folded){asaSchedule.Reset();return;}
            if(AsaVault.Default.Load()!=choice){ReadAsaChoice();return;}
            ReportAsa(result);
        }catch(Exception){
            if(!asaClosed&&!exitAfter&&asaChoice==choice)ReportAsa(new(AsaPhase.NeedsSetup));
        }
    }
    void StartAsaPatch(AsaConsent expected,ReleaseInfo release)
    {
        if(preview||asaClosed||exitAfter||current!=null||folded||expected!=asaChoice||
           expected.Mode!=AsaMode.Automatic||expected.Paused)return;
        StopAsaProbe();MarkAsaSeen();
        var vault=AsaVault.Default;
        RunOperation(async job=>{
            AsaReportState result;
            try{
                var root=SteamFiles.Root()??throw PatchCommit.Busy();
                var game=AsaAutomatic.Locate(expected,SteamFiles.Libraries(root))??throw AsaSteamPolicy.Changed();
                result=await AsaAutomatic.Install(vault,expected,game,release,root,job,()=>PatchCommit.Quiet(game.Lib),
                    AsaAutomatic.Login,Safety.For(quiet).DownloadWorkers);
            }catch(Exception){
                // A desktop launch during preflight is normal. This path has
                // no unguarded retry, and exposes no login error data.
                result=new(AsaPhase.NeedsSetup);
                try{
                    if(vault.Load()==expected&&job.Token.IsCancellationRequested){
                        vault.Change(expected,pause:true);result=new(AsaPhase.Paused);
                    }
                    else if(vault.Load()==expected&&SteamFiles.Running("steam"))result=new(AsaPhase.CloseSteam,release);
                    else if(vault.Load()==expected&&AsaInstall.Active())result=new(AsaPhase.Playing);
                }catch(Exception){}
            }
            return ()=>{
                if(asaInvalid||asaChoice?.Enabled!=true)return;
                if(result.Phase==AsaPhase.Applied)RegisteredPatch();
                ReportAsa(result);
                if(result.Phase==AsaPhase.Recovery)OpenAsa();
                else if(IsActive&&WindowState!=WindowState.Minimized&&result.Phase is not
                    (AsaPhase.Applied or AsaPhase.Playing or AsaPhase.CloseSteam or AsaPhase.Offline))AsaOptions(Dismiss);
            };
        },true,true,Operation.AsaPatch);
    }
}
