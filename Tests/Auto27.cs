using ArkLite;
using ArkLite.Delta;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
internal static partial class Program
{
    static AsaGrant FakeLogin(ulong account=Case27.Owner)=>new(){Owner=account,Account="test-no-user",Refresh="DUMMY.local-fixture."+Guid.NewGuid().ToString("N")};
    static void AutoMirror27(string root,string client,bool online=false)
    {
        var live=AsaInstall.Find(SteamFiles.Libraries(client))??throw new IOException();
        var original=PatchLedger.Digest(live.Lib.Acf);
        using var x=new Case27(root);
        string record=File.ReadAllText(live.Lib.Acf);
        var dummy=new Regex("(\"LastOwner\"\\s+\")[0-9]+(\")",RegexOptions.CultureInvariant);
        Assert(dummy.Matches(record).Count==1,"original owner slot");
        File.WriteAllText(x.Lib.Acf,dummy.Replace(record,m=>m.Groups[1].Value+Case27.Owner+m.Groups[2].Value));
        Assert(x.Lib.Acf!=live.Lib.Acf&&!x.Lib.Root.StartsWith(live.Lib.Root,StringComparison.OrdinalIgnoreCase),"isolation");
        var game=AsaInstall.Read(x.Lib)!;
        var vault=new AsaVault(Path.Combine(x.Lib.Root,"mirror-consent.dat"));
        var input=File.ReadAllBytes(x.Lib.Acf);
        var intent=AsaEnrollment.Plan(game,vault,AsaMode.Alert,0,()=>{});
        Assert(intent.Target.Owner==Case27.Owner,"placeholder only");
        intent.Apply(vault,null,()=>{});
        var output=File.ReadAllBytes(x.Lib.Acf);
        int edits=input.Zip(output).Count(t=>t.First!=t.Second);
        Assert(input.Length==output.Length&&edits==(intent.Steam.Behavior==1?0:1),"only update preference changed");
        Assert(AsaSteamPolicy.Inspect(game).Behavior==1,"on demand confirmed");
        if(online){
            var state=AsaAutomatic.Probe(vault.Load()!,[x.Lib],()=>false,()=>true,AsaAutomatic.CheckPublic,default).GetAwaiter().GetResult();
            Assert(state.Phase is AsaPhase.Current or AsaPhase.Available,"public check");
            Console.WriteLine($"Public client check {state.Phase}, {game.Depots.Length} depots, no saved login.");
        }
        var off=vault.Forget(intent.Target,false);
        if(off.Prior!=null)AsaEnrollment.Restore(game,vault,off,()=>{});
        Assert(input.AsSpan().SequenceEqual(File.ReadAllBytes(x.Lib.Acf))&&vault.Load()==null,"full round-trip");
        Assert(PatchLedger.Digest(live.Lib.Acf)==original,"real steam record untouched");
        Console.WriteLine($"PASS isolated copy of Steam client record for build {game.Build}. Bytes changed {edits}. Restored exact baseline. No live writes.");
    }
    static void Auto27(string root)
    {
        static void Idle(){}
        foreach(int old in new[]{0,1,2,3}){
            using var x=new Case27(root);
            string path=Path.Combine(x.Lib.Root,"private","automatic.dat");
            var vault=new AsaVault(path);
            var acf=File.ReadAllText(x.Lib.Acf).Replace("\"AutoUpdateBehavior\"\t\t\"0\"","\"AutoUpdateBehavior\"\t\t\""+old+"\"");
            File.WriteAllText(x.Lib.Acf,acf);
            var game=AsaInstall.Read(x.Lib)!;
            Assert(!vault.Exists&&vault.Load()==null&&!Directory.Exists(Path.GetDirectoryName(path)),"off has no side effects");
            var intent=AsaEnrollment.Plan(game,vault,AsaMode.Alert,0,Idle);
            Assert(intent.Steam.Behavior==old&&File.ReadAllText(x.Lib.Acf)==acf&&!vault.Exists,"no write at confirmation");
            Rejected(()=>intent.Apply(vault,FakeLogin(),Idle),"alert mode cannot store a sign-in");
            intent.Apply(vault,null,Idle);
            Assert(AsaSteamPolicy.Inspect(game).Behavior==1&&vault.Load()==intent.Target,"enabled alerts");
            Rejected(()=>vault.Unlock(intent.Target),"alert has no Steam session");
            var pending=AsaEnrollment.Plan(game,vault,AsaMode.Automatic,10*AsaConsent.GB,Idle);
            Rejected(()=>pending.Apply(vault,null,Idle),"automatic requires QR");
            Rejected(()=>pending.Apply(vault,FakeLogin(5),Idle),"different account");
            Assert(vault.Load()==intent.Target,"incorrect QR retains old choice");
            var grant=FakeLogin();
            pending.Apply(vault,grant,Idle);
            byte[] encrypted=File.ReadAllBytes(path);
            Assert(!Encoding.UTF8.GetString(encrypted).Contains(grant.Refresh)&&!Encoding.UTF8.GetString(encrypted).Contains(grant.Account),"no plaintext stored");
            Assert(!grant.ToString().Contains(grant.Refresh)&&!pending.Target.ToString().Contains(grant.Account),"no secret in diagnostics");
            var reopened=new AsaVault(path);
            var config=reopened.Load()!;
            Assert(reopened.Unlock(config).Refresh==grant.Refresh&&config.Limit==10*AsaConsent.GB,"restart");
            Rejected(()=>reopened.Unlock(config with{Owner=3}),"bound to owner");
            Rejected(()=>reopened.Unlock(config with{Root="Z:\\"}),"bound to library");
            Rejected(()=>reopened.Unlock(config with{Maps="2399831"}),"bound to installed DLC");
            var paused=reopened.Change(config,pause:true);
            Rejected(()=>vault.Unlock(paused),"paused profile cannot connect");
            Rejected(()=>reopened.Change(config,pause:false),"stale change");
            var resumed=vault.Change(paused,pause:false,limit:0);
            Assert(reopened.Unlock(resumed).Refresh==grant.Refresh,"resume and remove cap");
            var prompts=reopened.Forget(resumed,true);
            Assert(prompts.Mode==AsaMode.Alert,"session removed, alerts remain");
            Rejected(()=>reopened.Unlock(resumed),"old record cannot open session");
            var disabled=reopened.Forget(prompts,false);
            if(old==1)Assert(!vault.Exists&&disabled.Prior==null,"do not restore user-selected on-launch");
            else{
                Assert(AsaEnrollment.Restore(game,vault,disabled,Idle),"restore previous policy");
                Assert(!vault.Exists,"scope cleared");
            }
            Assert(File.ReadAllText(x.Lib.Acf)==acf&&!File.Exists(x.Lib.For(Catalog.App).Acf),"complete restoration kept other apps untouched");
            Assert(!Directory.Exists(x.Lib.Work)||!Directory.EnumerateFiles(x.Lib.Work,"update-preference-*").Any(),"no residual record");
        }
        using(var x=new Case27(root)){
            var game=AsaInstall.Read(x.Lib)!;
            var file=Path.Combine(x.Lib.Root,"consent.dat");
            var vault=new AsaVault(file);
            var first=AsaEnrollment.Plan(game,vault,AsaMode.Automatic,0,Idle);
            Rejected(()=>first.Apply(vault,FakeLogin(),()=>throw PatchCommit.Busy()),"desktop client opened during opt in");
            Assert(!vault.Exists&&PatchLedger.Digest(x.Lib.Acf)==x.Acf,"refusal has no effects");
            string start=File.ReadAllText(x.Lib.Acf);
            File.WriteAllText(x.Lib.Acf,start+"\r\n");
            Rejected(()=>first.Apply(vault,FakeLogin(),Idle),"Steam edited settings before confirmation");
            Assert(!vault.Exists,"no token left");
            File.WriteAllText(x.Lib.Acf,start.Replace("\"AutoUpdateBehavior\"","\"AutoUpdateBehavior\" \"1\"\n\"AutoUpdateBehavior\""));
            Rejected(()=>AsaSteamPolicy.Inspect(game),"reject duplicate fields");
            File.WriteAllText(x.Lib.Acf,start);
            var accept=AsaEnrollment.Plan(game,vault,AsaMode.Automatic,0,Idle);
            int called=0;
            Rejected(()=>accept.Apply(vault,FakeLogin(),()=>{if(++called==4)throw PatchCommit.Busy();}),"interrupted right before changing preference");
            Assert(PatchLedger.Digest(x.Lib.Acf)==x.Acf&&vault.Load() is {Mode:AsaMode.Off},"fail closed");
            var next=AsaEnrollment.Plan(game,vault,AsaMode.Automatic,0,Idle);
            next.Apply(vault,FakeLogin(),Idle);
            var damaged=File.ReadAllBytes(file);
            damaged[damaged.Length/2]^=1;
            File.WriteAllBytes(file,damaged);
            Rejected(()=>vault.Load(),"reject damaged consent");
            vault.Clear(null,true);
            Assert(!File.Exists(file),"reset unreadable profile");
            File.WriteAllText(x.Lib.Acf,start);
            var scope=AsaEnrollment.Plan(game,vault,AsaMode.Alert,0,Idle);
            scope.Apply(vault,null,Idle);
            string changed=start.Replace("\"AutoUpdateBehavior\"\t\t\"0\"","\"AutoUpdateBehavior\"\t\t\"2\"");
            File.WriteAllText(x.Lib.Acf,changed);
            var off=vault.Forget(scope.Target,false);
            Assert(!AsaEnrollment.Restore(game,vault,off,Idle)&&File.ReadAllText(x.Lib.Acf)==changed,"respect newer user choice");
            File.WriteAllText(x.Lib.Acf,start);
            using var journal=x.Begin();
            Rejected(()=>AsaEnrollment.Plan(game,vault,AsaMode.Alert,0,Idle),"pending patch blocks preference changes");
        }
        Console.WriteLine($"PASS {checks} automatic update consent, setting and session checks");
    }
}
