using System.IO;
using System.Diagnostics;
using ArkLite;
using ArkLite.Delta;
internal static partial class Program
{
    static void Inspect27(string client,bool verify)
    {
        var libs=SteamFiles.Libraries(client);
        var game=AsaInstall.Find(libs)??throw new InvalidDataException("Expected current ASA");
        var server=AsaServer.Find(libs);
        Console.WriteLine($"Client build {game.Build}, complete {game.Ready}, DLC map count {game.Depots.Count(d=>d.Map!=null)}, pending recovery {PatchLedger.Pending(game.Lib)}");
        var old=PatchLedger.Digest(game.Lib.Acf);
        var route=game.PlanLaunch();
        Console.WriteLine($"Play decision {route.Step}, destination {route.SteamUri??"launcher only"}. No URI dispatched.");
        var mods=AsaModList.Read(game,default);
        Console.WriteLine($"CurseForge projects {mods.Items.Length}, names {mods.Items.Count(x=>x.VerifiedName)}, cosmetics tagged {mods.Items.Count(x=>x.Cosmetic)}, duplicate versions {mods.OldCopies}, unreadable {mods.Skipped}, logical bytes {mods.Items.Sum(x=>x.Bytes)}");
        var shelf=AsaWorlds.Inspect(game.Lib,false,default);
        foreach(var x in shelf.Live)Console.WriteLine($"{x.Area.Folder} -> {x.Count} files / {x.Bytes} bytes");
        if(server!=null){
            Console.WriteLine($"Dedicated server build {server.Build}, state {server.State}, target {server.Target}, ready {server.Ready}, running {server.Running()!=null}");
            var saves=AsaWorlds.Inspect(server.Lib,true,default);
            foreach(var x in saves.Live)Console.WriteLine($"Server {x.Area.Folder} -> {x.Count} files / {x.Bytes} bytes");
        }
        var report=AsaCompare.Scan(game,client,default);
        if(report.Changed>0){
            var whatIf=AsaAudit.Estimate(report,client,default);
            Console.WriteLine($"Historical estimate network {whatIf.Network} reused {whatIf.Reuse} recommended {whatIf.Free} changed {whatIf.Changed} count {whatIf.Count}");
            Assert(whatIf.Changed==report.Changed&&whatIf.Free>Storage.Reserve,"historical plan consistency");
        }
        if(verify){
            var clock=Stopwatch.StartNew();
            var plan=PatchIndex.Installed(client,game,default);
            long next=0;
            using var job=new Job(m=>{
                if(m.Done>=next){Console.WriteLine($"Progress {m.Done/1e9:F2} GB / {m.Total/1e9:F2} GB at {clock.Elapsed}");next=m.Done+15_000_000_000;}
            });
            var files=AsaFiles.Inspect(report,default);
            var result=AsaAudit.Check(game,plan,job,files.Select(AsaAction.Space));
            Console.WriteLine($"Checked {result.Checked} files, {result.Bytes} bytes, failures {result.Failed.Length}. Eligible aligned zero bytes {result.EmptyBytes}. Time {clock.Elapsed}.");
            Assert(result.Failed.Length==0&&result.Checked==plan.Files.Length&&result.Bytes==game.Size,"read-only full Steam digests");
        }
        Assert(PatchLedger.Digest(game.Lib.Acf)==old,"client ACF unchanged");
        Console.WriteLine("PASS read-only client inventory");
    }
}
