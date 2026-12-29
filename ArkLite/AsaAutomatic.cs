using ArkLite.Delta;

namespace ArkLite;

internal enum AsaPhase
{
    Off, Waiting, Current, Available, CloseSteam, Playing, SteamTransfer, Ready, OverLimit,
    Insufficient, Paused, NeedsSetup, Recovery, AuthExpired, Applied, Offline, Inspect, Missing
}
internal sealed record AsaReportState(AsaPhase Phase,ReleaseInfo? Target=null,PatchQuote? Quote=null,long Gap=0)
{
    internal bool HasUpdate=>Target!=null&&Phase is AsaPhase.Available or AsaPhase.Ready or AsaPhase.CloseSteam
        or AsaPhase.Insufficient or AsaPhase.OverLimit or AsaPhase.AuthExpired or AsaPhase.Inspect;
    internal bool NeedsAttention=>Phase is AsaPhase.Available or AsaPhase.CloseSteam or AsaPhase.Recovery
        or AsaPhase.AuthExpired or AsaPhase.Inspect or AsaPhase.NeedsSetup or AsaPhase.Insufficient or AsaPhase.OverLimit;
    internal static AsaReportState Off=>new(AsaPhase.Off);
}

internal enum AsaTick { Idle, Probe, Install, WaitForSteam, WaitForGame }
internal sealed class AsaSchedule
{
    internal static readonly TimeSpan Interval=TimeSpan.FromMinutes(30);
    internal DateTimeOffset Next {get;private set;}=DateTimeOffset.MinValue;
    DateTimeOffset last,startAt;
    bool hadBlocker;
    int offlineCount;
    internal void Reset(){Next=DateTimeOffset.MinValue;last=startAt=default;offlineCount=0;hadBlocker=false;}
    internal void Disarm()=>startAt=default;
    internal AsaTick Decide(DateTimeOffset now,AsaReportState report,bool desktop,bool playing,bool editing)
    {
        if(report is {Phase:AsaPhase.Ready,Target:not null}){
            if(playing)return AsaTick.WaitForGame;
            if(desktop)return AsaTick.WaitForSteam;
            if(startAt!=default&&now>=startAt&&now-startAt<TimeSpan.FromMinutes(2))
                return editing?AsaTick.Idle:AsaTick.Install;
            if(startAt!=default&&now<startAt&&startAt-now<=TimeSpan.FromSeconds(10))return AsaTick.Idle;
            // A stale announcement, clock change, or long suspension needs
            // another public check before signing in to the user's account.
            Reset();
        }
        return Due(now,desktop||playing)?AsaTick.Probe:AsaTick.Idle;
    }
    internal bool Due(DateTimeOffset now,bool blocked)
    {
        bool closed=hadBlocker&&!blocked;
        hadBlocker=blocked;
        if(closed)Next=now.AddSeconds(10);
        if(now<last){Next=now;last=default;}
        if(Next>now)return false;
        last=now;Next=now+Interval;
        return true;
    }
    internal void Complete(AsaPhase phase,DateTimeOffset now,bool triedSignIn=false)
    {
        startAt=phase==AsaPhase.Ready?now.AddSeconds(10):default;
        if(phase is AsaPhase.CloseSteam or AsaPhase.Playing)hadBlocker=true;
        if(phase==AsaPhase.Offline)offlineCount=Math.Min(4,offlineCount+1);else offlineCount=0;
        Next=now+(phase switch{
            AsaPhase.Offline when triedSignIn=>Interval,
            AsaPhase.Offline=>TimeSpan.FromMinutes(offlineCount switch{1=>2,2=>5,3=>15,_=>30}),
            AsaPhase.Playing or AsaPhase.Missing or AsaPhase.SteamTransfer=>TimeSpan.FromMinutes(3),
            AsaPhase.Insufficient=>TimeSpan.FromMinutes(5),
            AsaPhase.Ready=>TimeSpan.FromMinutes(2),
            _=>Interval
        });
    }
}

// A quote can defer work, never authorize it. A new patch (including a
// map-only change), new settings, or enough free space forces a fresh plan.
internal sealed record AsaDeferred(string Stamp,PatchQuote Quote)
{
    internal bool Valid=>Stamp is {Length:64}&&Stamp.All(char.IsAsciiHexDigit)&&
        Quote is {From:>0,Network:>=0,Reused:>=0}&&Quote.To>=Quote.From&&Quote.Required>=Storage.Reserve;
    static string Key(AsaInstall game,ReleaseInfo info){
        var list=info.Depots.OrderBy(p=>p.Pack.Depot).Select(p=>
            FormattableString.Invariant($"{p.Pack.Depot}/{p.Gid}/{p.Size}/{p.Network}/{p.Branch}"));
        return PatchLedger.Hash(Encoding.UTF8.GetBytes(game.Mark+"|"+info.Build+"|"+string.Join(",",list)));
    }
    internal static AsaDeferred Save(AsaInstall game,ReleaseInfo target,PatchQuote quote)=>new(Key(game,target),quote);
    internal AsaReportState? Block(AsaConsent config,AsaInstall game,ReleaseInfo info,long free){
        if(!Valid||Quote.From!=game.Build||Quote.To!=info.Build||Stamp!=Key(game,info))return null;
        var decision=AsaAutomatic.Budget(config,info,Quote,free);
        return decision.Phase is AsaPhase.OverLimit or AsaPhase.Insufficient?decision:null;
    }
}

// Detection uses public metadata. Only a specific new target for the same client,
// account, map selection and library can unlock an explicitly approved session.
internal static class AsaAutomatic
{
    internal static async Task<ReleaseInfo> CheckPublic(Selection selection,CancellationToken ct)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(100));
        try{
            await using var session=new SteamSession(true);
            await session.PublicInfoAsync(timeout.Token);
            return await session.ReleaseAsync(selection,timeout.Token);
        }catch(OperationCanceledException)when(!ct.IsCancellationRequested){throw new TimeoutException();}
    }
    internal static AsaInstall? Locate(AsaConsent config,IEnumerable<Library> libraries)
    {
        var all=libraries.Select(l=>l.For(AsaInstall.Id)).ToArray();
        // Only resolve a root learned from the local Steam client.
        var lib=all.SingleOrDefault(l=>string.Equals(config.Root,l.Root,StringComparison.OrdinalIgnoreCase));
        if(lib==null||all.Any(l=>l!=lib&&(File.Exists(l.Acf)||l.IsTransferring)))return null;
        return AsaInstall.Read(lib);
    }
    internal static AsaPhase Gate(AsaConsent config,AsaInstall game)
    {
        if(!config.Enabled)return AsaPhase.Off;
        if(PatchLedger.Pending(game.Lib))return AsaPhase.Recovery;
        if(config.Paused)return AsaPhase.Paused;
        if(!game.CanPlan||game.Lib.IsTransferring)return AsaPhase.SteamTransfer;
        var state=AsaSteamPolicy.Inspect(game);
        if(!config.Matches(game,state))return AsaPhase.NeedsSetup;
        PatchCommit.Check(game,config.Owner,game.Target!=0?game.Target:game.Build);
        if(AsaWorlds.Interrupted(game.Lib,false)!=null)return AsaPhase.Recovery;
        return AsaPhase.Waiting;
    }
    internal static async Task<AsaReportState> Probe(AsaConsent config,IEnumerable<Library> libraries,
        Func<bool> playing,Func<bool> desktop,Func<Selection,CancellationToken,Task<ReleaseInfo>> query,CancellationToken ct)
    {
        if(!config.Enabled)return AsaReportState.Off;
        var game=Locate(config,libraries);
        if(game==null)return new(AsaPhase.Missing);
        var reason=Gate(config,game);
        if(reason!=AsaPhase.Waiting)return new(reason);
        if(playing())return new(AsaPhase.Playing);
        var sel=AsaCatalog.Pick(game.Depots.Select(d=>d.Id));sel.Validate();
        ReleaseInfo info;
        try{info=await query(sel,ct);}
        catch(Exception)when(!ct.IsCancellationRequested){return new(AsaPhase.Offline);}
        ct.ThrowIfCancellationRequested();
        var now=AsaInstall.Read(game.Lib);
        if(now==null||now.Mark!=game.Mark)return new(AsaPhase.Waiting);
        reason=Gate(config,now);
        if(reason!=AsaPhase.Waiting)return new(reason);
        if(PatchIndex.Matches(info,game))return new(AsaPhase.Current);
        if(!PatchIndex.Available(info,game))return new(AsaPhase.NeedsSetup);
        PatchCommit.Check(game,config.Owner,info.Build);
        if(config.Mode==AsaMode.Alert)return new(AsaPhase.Available,info);
        if(playing())return new(AsaPhase.Playing);
        if(config.Deferred?.Block(config,now,info,now.Lib.Free) is {} deferred)return deferred;
        return new(desktop()?AsaPhase.CloseSteam:AsaPhase.Ready,info);
    }
    internal static AsaReportState Budget(AsaConsent config,ReleaseInfo target,PatchQuote quote,long free)
    {
        if(config.Mode!=AsaMode.Automatic||config.Paused||quote.To!=target.Build||quote.Network<0||quote.Required<Storage.Reserve)
            return new(AsaPhase.Inspect,target,quote);
        if(config.Limit>0&&quote.Network>config.Limit)return new(AsaPhase.OverLimit,target,quote);
        if(free<quote.Required)return new(AsaPhase.Insufficient,target,quote,quote.Required-Math.Max(0,free));
        return new(AsaPhase.Ready,target,quote);
    }
    internal static async Task<AsaPatchSource> Login(AsaGrant token,CancellationToken ct)
    {
        var session=await SteamSession.ForAutomaticAsync(token,token.Owner,ct);
        return AsaPatchSource.From(session) with{Session=session};
    }
    internal static async Task<AsaReportState> Install(AsaVault vault,AsaConsent config,AsaInstall game,ReleaseInfo target,
        string client,Job job,Action quiet,Func<AsaGrant,CancellationToken,Task<AsaPatchSource>> login,int parallel)
    {
        if(config.Mode!=AsaMode.Automatic||config.Paused||!game.Lib.IsAsa||vault.Load()!=config)throw AsaSteamPolicy.Changed();
        quiet();
        if(Gate(config,game)!=AsaPhase.Waiting||!PatchIndex.Available(target,game)||
            AsaInstall.Read(game.Lib)?.Mark!=game.Mark)throw AsaSteamPolicy.Changed();
        var ct=job.Token;
        var lib=game.Lib;
        PatchCommit.Check(game,config.Owner,target.Build);
        var original=PatchLedger.Digest(lib.Acf);
        void Status(string note)=>job.Report(new(L.S("Автообновление Ascended"),note),true);
        Status(L.S("Проверяю установку"));
        AsaGrant credential;
        try{credential=vault.Unlock(config);}
        catch(AsaAuthExpired){vault.Forget(config,true);return new(AsaPhase.AuthExpired,target);}
        // If this process stops, a reboot, a cancelled download, or a failed
        // commit must never automatically start another write. Only disarm after
        // success or a safe preflight deferral.
        var hold=vault.Change(config,pause:true);
        void Guard(){
            quiet();
            if(vault.Load()!=hold||!hold.SameInstallation(game))throw AsaSteamPolicy.Changed();
        }
        AsaReportState Release(AsaReportState result,AsaConsent.History? history=null){
            var budget=result.Phase is AsaPhase.Insufficient or AsaPhase.OverLimit?
                AsaDeferred.Save(game,target,result.Quote!):null;
            if(vault.Load()==hold)vault.Change(hold,pause:false,completed:history,deferred:budget);
            return result;
        }
        bool connecting=false;
        try{
            Guard();
            var run=AsaPatchRun.Inspect(lib,target.Build,null,client,Guard,ct);
            if(run.Record!=original||run.Game.Mark!=game.Mark||!config.Matches(game,AsaSteamPolicy.Inspect(game)))
                throw AsaSteamPolicy.Changed();
            Status(L.S("Подключаюсь к Steam…"));
            connecting=true;
            await using var session=await login(credential,ct);
            if(session.Owner!=config.Owner)throw new AsaAuthExpired();
            connecting=false;
            AsaReportState? decision=null;
            Task<bool> Approve(PatchQuote quote,long free){
                Guard();ct.ThrowIfCancellationRequested();
                if(!config.Matches(game,AsaSteamPolicy.Inspect(game)))throw AsaSteamPolicy.Changed();
                decision=Budget(config,target,quote,free);
                return Task.FromResult(decision.Phase==AsaPhase.Ready);
            }
            if(!await run.Execute(session,job,Guard,Status,Approve,parallel,announced:target))
                return Release(decision??throw AsaSteamPolicy.Changed());
            var receipt=AsaInstall.Read(lib);
            if(decision?.Quote is not {} q||PatchLedger.Pending(lib)||receipt==null||!receipt.Ready||
                !PatchIndex.Matches(target,receipt)||!config.Matches(receipt,AsaSteamPolicy.Inspect(receipt)))
                throw AsaSteamPolicy.Changed();
            return Release(new(AsaPhase.Applied,target,q),new(q.From,q.To,q.Network,q.Reused,DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
        }catch(AsaAuthExpired){
            if(vault.Load()==hold)vault.Forget(hold,true);
            return new(AsaPhase.AuthExpired,target);
        }catch(Exception)when(ct.IsCancellationRequested){
            return new(PatchLedger.Pending(lib)?AsaPhase.Recovery:AsaPhase.Paused);
        }catch(Exception){
            if(PatchLedger.Pending(lib))return new(AsaPhase.Recovery);
            if(connecting&&vault.Load()==hold)return Release(new(AsaPhase.Offline,target));
            return new(AsaPhase.Inspect,target);
        }
    }
}
