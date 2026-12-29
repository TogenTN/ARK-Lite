using ArkLite;
using ArkLite.Delta;
using System.IO;

internal static partial class Program
{
    static async Task AutoFlow27(string root)
    {
        using(var x=new Case27(root)){
            var lib=x.Lib;
            var vault=new AsaVault(Path.Combine(lib.Root,"conf"));
            var game=AsaInstall.Read(lib)!;
            var target=new ReleaseInfo(x.Set.After.Build,x.Set.After.Depots,AsaInstall.Id);
            var current=new ReleaseInfo(x.Set.Before.Build,x.Set.Before.Depots,AsaInstall.Id);
            var intent=AsaEnrollment.Plan(game,vault,AsaMode.Automatic,5*AsaConsent.GB,()=>{});
            intent.Apply(vault,FakeLogin(),()=>{});
            PatchIndex.SaveCurrent(lib,x.Set.Before);
            var schedule=new AsaSchedule();
            DateTimeOffset time=DateTimeOffset.FromUnixTimeSeconds(1700000000);
            int queries=0,logins=0;
            AsaReportState report=new(AsaPhase.Waiting);
            bool desktop=true,playing=false,editing=false;
            AsaTick Tick(int seconds)=>schedule.Decide(time.AddSeconds(seconds),report,desktop,playing,editing);
            async Task Receive(int seconds,ReleaseInfo release){
                report=await AsaAutomatic.Probe(vault.Load()!,[lib],()=>playing,()=>desktop,
                    (_,ct)=>{queries++;return Task.FromResult(release);},default);
                schedule.Complete(report.Phase,time.AddSeconds(seconds));
            }
            Assert(Tick(0)==AsaTick.Probe,"check immediately when enabled");
            await Receive(0,current);
            Assert(Tick(12)==AsaTick.Idle&&Tick(1799)==AsaTick.Idle&&Tick(1800)==AsaTick.Probe,"read-only cadence");
            await Receive(1800,target);
            Assert(report.Phase==AsaPhase.CloseSteam&&Tick(1810)==AsaTick.Idle,"notification while Steam runs");
            desktop=false;
            Assert(Tick(1812)==AsaTick.Idle&&Tick(1824)==AsaTick.Probe,"wait for Steam to finish writing");
            await Receive(1824,target);
            Assert(report.Phase==AsaPhase.Ready&&Tick(1832)==AsaTick.Idle,"grace period before installing");
            editing=true;
            Assert(Tick(1836)==AsaTick.Idle&&Tick(1884)==AsaTick.Idle,"do not interrupt edits");
            editing=false;playing=true;
            Assert(Tick(1885)==AsaTick.WaitForGame,"game launched before commit");
            report=new(AsaPhase.Playing);schedule.Complete(report.Phase,time.AddSeconds(1885));
            playing=false;
            Assert(Tick(1890)==AsaTick.Idle&&Tick(1902)==AsaTick.Probe,"fast exit observed even between ticks");
            await Receive(1902,target);
            desktop=true;
            Assert(Tick(1914)==AsaTick.WaitForSteam,"Steam reopened before install");
            desktop=false;
            Assert(Tick(6000)==AsaTick.Probe,"suspend and wake require fresh announcement");
            await Receive(6000,target);
            Assert(Tick(4000)==AsaTick.Probe,"wall clock moved backwards");
            await Receive(4000,target);
            Assert(Tick(4012)==AsaTick.Install&&logins==0&&x.Fetched==0&&queries==6,"authorize only after all gates");
            schedule.Disarm();Assert(Tick(4013)==AsaTick.Probe,"cancel invalidates queued decision");
            var cfg=vault.Load()!;
            var large=PatchQuote.For(x.Set) with{Network=cfg.Limit+1};
            var blocked=AsaDeferred.Save(game,target,large);
            var limited=vault.Change(cfg,deferred:blocked);
            Assert(new AsaVault(Path.Combine(lib.Root,"conf")).Load()?.Deferred==blocked,"survives reopening");
            for(int tick=0;tick<48;tick++){
                await Receive(4200+1800*tick,target);
                Assert(report.Phase==AsaPhase.OverLimit&&Tick(4212+1800*tick)==AsaTick.Idle,"no repeated login for unchanged oversized patch");
            }
            Assert(logins==0&&x.Fetched==0&&!PatchLedger.Pending(lib),"whole day without touching payload");
            var changed=target with{Depots=target.Depots.Select(p=>p.Pack.Dlc==0?p:p with{Gid=p.Gid+1}).ToArray()};
            await Receive(92000,changed);
            Assert(report.Phase==AsaPhase.Ready,"new map invalidates old cap decision");
            var resumed=vault.Change(limited,limit:0);
            Assert(resumed.Deferred==null,"limit change clears quote");
            var need=PatchQuote.For(x.Set) with{Required=lib.Free+20*AsaConsent.GB};
            var space=AsaDeferred.Save(game,target,need);
            Assert(space.Block(resumed,game,target,need.Required-1) is {Phase:AsaPhase.Insufficient,Gap:1},"free space re-evaluated without user login");
            Assert(space.Block(resumed,game,target,need.Required)==null,"recalculate once space is available");
            var low=vault.Change(resumed,deferred:space);
            await Receive(92010,target);
            Assert(report.Phase==AsaPhase.Insufficient&&x.Fetched==0,"low space survives reopening");
            var paused=vault.Change(low,pause:true);
            int before=queries;
            await Receive(92022,target);
            Assert(report.Phase==AsaPhase.Paused&&queries==before&&paused.Deferred==null,"pause suppresses pending work");
            var ready=vault.Change(paused,pause:false);
            var start=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var feed=new TaskCompletionSource<ReleaseInfo>(TaskCreationOptions.RunContinuationsAsynchronously);
            var pending=AsaAutomatic.Probe(ready,[lib],()=>false,()=>false,(_,_)=>{start.SetResult();return feed.Task;},default);
            await start.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var revoked=vault.Forget(ready,true);
            feed.SetResult(target);
            var stale=await pending;
            Assert(stale.Phase==AsaPhase.Ready,"a late public reply may still contain a release");
            using var job=new Job(_=>{});
            bool refused=false;
            try{await AsaAutomatic.Install(vault,ready,game,target,root,job,()=>{},(_,_)=>{
                logins++;return Task.FromResult(Source27(x.Set.After,x.Fetch));
            },1);}catch(IOException){refused=true;}
            Assert(refused&&logins==0&&vault.Load()==revoked&&x.Fetched==0,"disable wins over stale timer");
            var oneTime=AsaPatchRun.Inspect(lib,target.Build,null,root,()=>{},default);
            int asks=0;
            bool accepted=await oneTime.Execute(Source27(x.Set.After,x.Fetch),job,()=>{},_=>{},(q,free)=>{
                asks++;Assert(q.To==target.Build&&q.Network==x.Set.Network&&free>=q.Required,"show accurate estimate");return Task.FromResult(false);
            },2);
            Assert(!accepted&&asks==1&&x.Fetched==0&&!PatchLedger.Pending(lib),"declining one-time QR quote leaves game unchanged");
            Assert(await oneTime.Execute(Source27(x.Set.After,x.Fetch),job,()=>{},_=>{},(_,_)=>Task.FromResult(true),2),"one-time interactive install");
            Assert(vault.Load()==revoked,"manual approval never upgrades to full automatic");
            x.Check(true);
        }
        foreach(bool rollback in new[]{false,true}){
            using var x=new Case27(root);
            var lib=x.Lib;var vault=new AsaVault(Path.Combine(lib.Root,"auto"));
            var game=AsaInstall.Read(lib)!;
            var next=x.Set.After;
            var target=new ReleaseInfo(next.Build,next.Depots,AsaInstall.Id);
            var opt=AsaEnrollment.Plan(game,vault,AsaMode.Automatic,0,()=>{});
            opt.Apply(vault,FakeLogin(),()=>{});
            PatchIndex.SaveCurrent(lib,x.Set.Before);
            string original=PatchLedger.Digest(lib.Acf);
            using var job=new Job(_=>{});
            var result=await AsaAutomatic.Install(vault,opt.Target,game,target,root,job,()=>{},(_,_)=>Task.FromResult(
                Source27(next,(d,part,b,ct)=>{
                    if(x.Fetched==1)job.Cancel();
                    return x.Fetch(d,part,b,ct);
                })),1);
            Assert(result.Phase==AsaPhase.Recovery&&PatchLedger.Pending(lib)&&vault.Load()!.Paused,"stopping a real block transfer requires recovery");
            Assert(PatchLedger.Digest(lib.Acf)==original,"no unverified Steam registration");
            int reads=0;
            var paused=vault.Load()!;
            var probe=await AsaAutomatic.Probe(paused,[lib],()=>false,()=>false,(_,_)=>{reads++;return Task.FromResult(target);},default);
            Assert(probe.Phase==AsaPhase.Recovery&&reads==0,"no unattended resume after forced stop");
            using var second=new Job(_=>{});
            using(var ledger=PatchLedger.Open(lib)){
                if(rollback)new PatchTransaction(ledger,second,()=>{}).Undo();
                else{
                    var run=AsaPatchRun.Inspect(lib,0,ledger,root,()=>{},default);
                    Assert(await run.Execute(Source27(next,x.Fetch),second,()=>{},_=>{},
                        (_,_)=>throw new Exception("re-quote while recovering"),1),"manual resume of interrupted automatic patch");
                }
            }
            Assert(vault.Load()==paused&&!PatchLedger.Pending(lib),"explicit rearm still required");
            var after=AsaInstall.Read(lib)!;
            var disabled=vault.Forget(paused,false);
            Assert(AsaEnrollment.Restore(after,vault,disabled,()=>{}),"undo on-demand option after interruption");
            x.Check(!rollback);
        }
        Console.WriteLine($"PASS {checks} launcher timer, 24-hour deferral, cancellation, consent race, one-time update and recovery checks");
    }
}
