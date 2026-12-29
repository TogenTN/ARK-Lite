using ArkLite;
using ArkLite.Delta;
using System.IO;
using SteamKit2;
internal static partial class Program
{
    static AsaPatchSource Source27(TransferPlan target,FetchBlock fetch,ulong owner=Case27.Owner)=>
        new(owner,(_,_)=>Task.FromResult(new ReleaseInfo(target.Build,target.Depots,AsaInstall.Id)),(_,_,_,_)=>Task.FromResult(target),fetch);

    static async Task AutoCycle27(string root)
    {
        var time=DateTimeOffset.UtcNow;
        var timer=new AsaSchedule();
        Assert(timer.Due(time,true)&&!timer.Due(time.AddSeconds(2),true),"initial and duplicate ticks");
        timer.Complete(AsaPhase.CloseSteam,time);
        Assert(!timer.Due(time.AddMinutes(2),false)&&timer.Due(time.AddMinutes(2).AddSeconds(12),false),"check after Steam exits");
        timer.Complete(AsaPhase.Offline,time);
        Assert(timer.Next==time.AddMinutes(2),"offline retry");
        timer.Complete(AsaPhase.Offline,time);Assert(timer.Next==time.AddMinutes(5),"retry backoff");
        timer.Complete(AsaPhase.Offline,time,triedSignIn:true);Assert(timer.Next==time.AddMinutes(30),"no rapid retries of a stored login");
        timer.Complete(AsaPhase.Current,time);Assert(timer.Next==time.AddMinutes(30),"normal cadence");
        foreach(var invalid in new[]{EResult.Expired,EResult.Revoked,EResult.InvalidPassword,EResult.AccessDenied,
            EResult.RequirePasswordReEntry,EResult.CachedCredentialInvalid,EResult.AccountLockedDown,EResult.RestrictedDevice})
            Assert(SteamSession.NeedFreshApproval(invalid),"invalid session");
        foreach(var ok in new[]{EResult.OK,EResult.NoConnection,EResult.ServiceUnavailable,EResult.RateLimitExceeded,
            EResult.AccountLoginDeniedThrottle,EResult.ConnectFailed})
            Assert(!SteamSession.NeedFreshApproval(ok),"no false revocation");
        using(var x=new Case27(root)){
            var lib=x.Lib;
            var vault=new AsaVault(Path.Combine(lib.Root,"profile"));
            var game=AsaInstall.Read(lib)!;
            var a=x.Set.Before;var b=x.Set.After;
            var target=new ReleaseInfo(b.Build,b.Depots,AsaInstall.Id);
            int requests=0;
            Task<AsaReportState> Probe(AsaConsent config,bool steam=false,bool playing=false)=>AsaAutomatic.Probe(config,[lib],()=>playing,()=>steam,(_,_)=>{
                requests++;return Task.FromResult(target);
            },default);
            var alerts=AsaEnrollment.Plan(game,vault,AsaMode.Alert,0,()=>{});
            alerts.Apply(vault,null,()=>{});
            Assert((await Probe(alerts.Target)).Phase==AsaPhase.Available,"notification without login");
            Assert((await Probe(alerts.Target with{Mode=AsaMode.Off})).Phase==AsaPhase.Off&&requests==1,"off does not contact Steam");
            var auto=AsaEnrollment.Plan(game,vault,AsaMode.Automatic,AsaConsent.GB*10,()=>{});
            auto.Apply(vault,FakeLogin(),()=>{});
            var expected=auto.Target;
            Assert((await Probe(expected,playing:true)).Phase==AsaPhase.Playing&&requests==1,"no probe while playing");
            Assert((await Probe(expected,steam:true)).Phase==AsaPhase.CloseSteam,"wait for desktop exit");
            Assert((await Probe(expected with{Owner=2})).Phase==AsaPhase.NeedsSetup,"account mismatch");
            Assert((await Probe(expected with{Maps="2399831"})).Phase==AsaPhase.NeedsSetup,"DLC change");
            Assert((await Probe(expected with{Root="Z:\\"})).Phase==AsaPhase.Missing,"no arbitrary config path");
            Assert((await Probe(expected with{Directory=default})).Phase==AsaPhase.NeedsSetup,"different install in same path");
            Assert((await Probe(expected)).Phase==AsaPhase.Ready&&requests==3,"new release ready");
            var quote=new PatchQuote(a.Build,b.Build,expected.Limit,0,Storage.Reserve+10);
            Assert(AsaAutomatic.Budget(expected,target,quote,quote.Required).Phase==AsaPhase.Ready,"exact limits");
            Assert(AsaAutomatic.Budget(expected,target,quote with{Network=expected.Limit+1},quote.Required).Phase==AsaPhase.OverLimit,"one byte over transfer cap");
            Assert(AsaAutomatic.Budget(expected,target,quote,quote.Required-1) is {Phase:AsaPhase.Insufficient,Gap:1},"one byte under space requirement");
            Assert(AsaAutomatic.Budget(alerts.Target,target,quote,long.MaxValue).Phase==AsaPhase.Inspect,"never grant alert mode");
            Directory.CreateDirectory(lib.Work);PatchIndex.SaveCurrent(lib,a);
            int logins=0;
            using var job=new Job(_=>{});
            async Task Install(TransferPlan next){
                target=new(next.Build,next.Depots,AsaInstall.Id);
                var cfg=vault.Load()!;
                var state=await Probe(cfg);
                var now=AsaInstall.Read(lib)!;
                Assert(state.Phase==AsaPhase.Ready&&state.HasUpdate,"eligible update");
                var report=await AsaAutomatic.Install(vault,cfg,now,target,root,job,()=>{},(login,ct)=>{
                    login.Check(Case27.Owner);logins++;return Task.FromResult(Source27(next,x.Fetch));
                },2);
                Assert(report.Phase==AsaPhase.Applied&&report.Quote?.To==target.Build,"automated publication "+report.Phase);
                var current=AsaInstall.Read(lib)!;
                var after=vault.Load()!;
                Assert(!after.Paused&&after.Last?.After==next.Build&&after.Mode==AsaMode.Automatic,"durable successful history");
                Assert((await Probe(after)).Phase==AsaPhase.Current&&!PatchLedger.Pending(lib),"no second patch");
                Assert(AsaSteamPolicy.Inspect(current).Behavior==1,"on-demand preserved");
                Assert(PatchIndex.Matches(PatchIndex.Installed(root,current,default),current),"fresh local receipt");
                Assert(AsaAudit.Check(current,next,job).Failed.Length==0,"audit after update");
                Assert(File.ReadAllText(x.FileName(Case27.Guard))=="keep","save unchanged");
            }
            await Install(b);
            TransferPlan Mix(uint build,TransferPlan baseFiles,TransferPlan maps,ulong first,ulong dlc)=>
                baseFiles with{Build=build,Depots=baseFiles.Depots.Select(d=>d.Pack.Dlc==0?d with{Gid=first}:
                    maps.Depots.Single(v=>v.Pack==d.Pack) with{Gid=dlc}).ToArray(),
                    Files=baseFiles.Files.Where(f=>f.Depot==AsaInstall.Base).Concat(maps.Files.Where(f=>f.Depot!=AsaInstall.Base)).ToArray()};
            await Install(Mix(102,b,a,102,303));
            await Install(Mix(103,a,a,574,303));
            await Install(Mix(104,b,b,575,304));
            int fetched=x.Fetched;
            await Install(Mix(105,b,b,576,304));
            Assert(x.Fetched==fetched&&logins==5,"metadata-only release does not fetch blocks");
            var closed=vault.Forget(vault.Load()!,false);
            Assert(AsaEnrollment.Restore(AsaInstall.Read(lib)!,vault,closed,()=>{}),"restore even after several updates");
            Assert(AsaInstall.Read(lib)!.Build==105&&AsaSteamPolicy.Inspect(AsaInstall.Read(lib)!).Behavior==0,"only previous setting restored");
            Console.WriteLine("PASS five consecutive automatic releases including map-only and metadata-only, scoped rollback of settings");
        }
        foreach(string fault in new[]{"expired","wrong owner","network","changed release","same build changed DLC","cancel","damaged bytes","Steam reopened","setting changed"}){
            using var x=new Case27(root);
            using var job=new Job(_=>{});
            var lib=x.Lib;var game=AsaInstall.Read(lib)!;
            var vault=new AsaVault(Path.Combine(lib.Root,"profile"));
            var intent=AsaEnrollment.Plan(game,vault,AsaMode.Automatic,0,()=>{});
            intent.Apply(vault,FakeLogin(),()=>{});
            PatchIndex.SaveCurrent(lib,x.Set.Before);
            string before=PatchLedger.Digest(lib.Acf);
            var next=x.Set.After;
            var target=new ReleaseInfo(next.Build,next.Depots,AsaInstall.Id);
            bool entered=false;
            void Guard(){if(fault=="Steam reopened"&&entered)throw PatchCommit.Busy();}
            var result=await AsaAutomatic.Install(vault,intent.Target,game,target,root,job,Guard,(_,ct)=>{
                entered=true;
                if(fault=="expired")throw new AsaAuthExpired();
                if(fault=="network")throw new TimeoutException();
                if(fault=="cancel")job.Cancel();
                if(fault=="setting changed")vault.Forget(vault.Load()!,true);
                if(fault=="same build changed DLC")
                    next=next with{Depots=next.Depots.Select(p=>p.Pack.Dlc!=0?p with{Gid=p.Gid+44}:p).ToArray()};
                var source=Source27(fault=="changed release"?next with{Build=381}:next,
                    fault=="damaged bytes"?(_,_,_,_)=>Task.FromResult(0):x.Fetch,fault=="wrong owner"?32:Case27.Owner);
                return Task.FromResult(source);
            },1);
            var now=vault.Load()!;
            Assert(entered&&PatchLedger.Digest(lib.Acf)==before,"no publication "+fault);
            if(fault=="same build changed DLC")Assert(x.Fetched==0&&!PatchLedger.Pending(lib),"release changed between anonymous & owned requests");
            if(fault is "expired" or "wrong owner"){
                Assert(result.Phase==AsaPhase.AuthExpired&&now.Mode==AsaMode.Alert,"expired falls back to alert");
                Rejected(()=>vault.Unlock(intent.Target),"expired token removed");
            }else if(fault=="network")Assert(result.Phase==AsaPhase.Offline&&result.Target==target&&now.Mode==AsaMode.Automatic&&!now.Paused,"temporary connection issue");
            else if(fault=="setting changed")Assert(now.Mode==AsaMode.Alert&&result.Phase==AsaPhase.Inspect,"revocation wins");
            else if(fault=="damaged bytes"){
                Assert(now.Paused&&result.Phase==AsaPhase.Recovery&&PatchLedger.Pending(lib),"recovery required");
                using var ledger=PatchLedger.Open(lib);
                new PatchTransaction(ledger,job,()=>{}).Undo();
            }else Assert(now.Paused&&result.Phase is AsaPhase.Inspect or AsaPhase.Paused,"pause after "+fault);
            Assert(!PatchLedger.Pending(lib),"undo completed "+fault);
            foreach(var file in x.Set.Before.Files)PatchTransaction.Verify(x.FileName(file.Name),file,null,default);
            Assert(File.ReadAllText(x.FileName(Case27.Guard))=="keep","world kept "+fault);
        }
        Console.WriteLine($"PASS {checks} scheduling, automatic update and interrupted session checks");
    }
}
