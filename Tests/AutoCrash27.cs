using ArkLite;
using ArkLite.Delta;
using System.IO;
using System.Diagnostics;

internal static partial class Program
{
    // Only generated fixtures and the dummy owner. The child never reaches a
    // Steam endpoint. Exit deliberately skips every finally in the child.
    static void CrashWatchWorker27(Case27 x,string scratch,string expected,string where,Job job)
    {
        var lib=x.Lib;
        var vault=new AsaVault(Path.Combine(lib.Root,"test-automatic.dat"));
        var game=AsaInstall.Read(lib)??throw new InvalidDataException();
        var state=AsaSteamPolicy.Inspect(game);
        if(expected!=x.Acf||state.Owner!=Case27.Owner||vault.Exists||PatchLedger.Pending(lib)||
           !PatchIndex.Matches(x.Set.Before,game)||state.Behavior!=0||
           File.ReadAllText(x.FileName(Case27.Guard))!="keep")throw new InvalidDataException();
        var intent=AsaEnrollment.Plan(game,vault,AsaMode.Automatic,0,()=>{});
        intent.Apply(vault,FakeLogin(),()=>{
            if(where=="auto-setup"&&AsaSteamPolicy.Inspect(game).Behavior==1)Environment.Exit(85);
        });
        PatchIndex.SaveCurrent(lib,x.Set.Before);
        var target=new ReleaseInfo(x.Set.After.Build,x.Set.After.Depots,AsaInstall.Id);
        AsaAutomatic.Install(vault,intent.Target,game,target,scratch,job,()=>{},(grant,_)=>{
            if(grant.Owner!=Case27.Owner||grant.Account!="test-no-user")throw new InvalidDataException();
            if(where=="auto-login")Environment.Exit(86);
            return Task.FromResult(Source27(x.Set.After,(d,block,buffer,ct)=>{
                if(x.Fetched>0&&where=="auto-transfer")Environment.Exit(87);
                return x.Fetch(d,block,buffer,ct);
            }));
        },1).GetAwaiter().GetResult();
    }
    static void CrashWatch27(string root,Job job)
    {
        foreach(var (where,exit) in new[]{("auto-setup",85),("auto-login",86),("auto-transfer",87)}){
            using var x=new Case27(root);
            var lib=x.Lib;
            string initial=PatchLedger.Digest(lib.Acf);
            var worker=new ProcessStartInfo(Environment.ProcessPath!){
                UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Directory.GetCurrentDirectory()};
            foreach(string arg in new[]{"worker27",Path.GetFileName(lib.Root)[8..],initial,where})worker.ArgumentList.Add(arg);
            using var child=Process.Start(worker)??throw new IOException();
            if(!child.WaitForExit(90000)){child.Kill();child.WaitForExit();throw new TimeoutException();}
            Assert(child.ExitCode==exit,"forced exit "+where);
            var vault=new AsaVault(Path.Combine(lib.Root,"test-automatic.dat"));
            var choice=vault.Load()??throw new InvalidDataException();
            Assert(choice.Prior==0&&(exit==85?choice.Mode==AsaMode.Off:choice.Mode==AsaMode.Automatic&&choice.Paused),
                "persistent state fails closed "+where);
            Rejected(()=>vault.Unlock(choice),"stopped process cannot silently sign back in");
            int requests=0;
            var observe=AsaAutomatic.Probe(choice,[lib],()=>false,()=>false,(_,_)=>{
                ++requests;throw new Exception("No automatic retry");
            },default).GetAwaiter().GetResult();
            var expected=exit switch{85=>AsaPhase.Off,86=>AsaPhase.Paused,_=>AsaPhase.Recovery};
            Assert(requests==0&&observe.Phase==expected,"cold restart blocks reentry "+where);
            Assert(PatchLedger.Pending(lib)==(exit==87),"pending only after transfer began");
            if(exit==87){
                using var checkpoint=PatchLedger.Open(lib);
                new PatchTransaction(checkpoint,job,()=>{}).Undo();
            }
            var off=choice.Enabled?vault.Forget(choice,false):choice;
            Assert(AsaEnrollment.Restore(AsaInstall.Read(lib)!,vault,off,()=>{}),"can restore previous setting "+where);
            Assert(!vault.Exists&&PatchLedger.Digest(lib.Acf)==initial,"no session, exact original record "+where);
            x.Check(false);
            Console.WriteLine("PASS forced exit with no automatic restart "+where);
        }
    }
}
