using ArkLite;

internal static partial class Program
{
    static async Task PublicAsa26()
    {
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(85));
        await using var session=new SteamSession(true);
        await session.PublicInfoAsync(stop.Token);
        Assert(session.ServerCount==0&&session.Owner==0,"anonymous check skipped download setup");
        var desired=AsaCatalog.Pick(AsaCatalog.Packs.Select(p=>p.Depot));
        var release=await session.ReleaseAsync(desired,stop.Token);
        Console.WriteLine($"public metadata: {release.App}/{release.Build}");
        foreach(var d in release.Depots)Console.WriteLine($"{d.Pack.Depot} {d.Pack.Title} {d.Size} wire={d.Network}");
        Assert(release.App==AsaInstall.Id&&release.Depots.Length==desired.Depots.Length,"current ASA metadata");
        try{
            await session.PrepareAsync(release,_=>{},stop.Token);
            throw new Exception("authenticated access required");
        }catch(InvalidOperationException){Console.WriteLine("PASS anonymous access to file download is denied");}
    }
    static void ReadAsa26(string steam)
    {
        var libs=SteamFiles.Libraries(steam);
        var game=AsaInstall.Find(libs)??throw new InvalidOperationException("no installed ASA");
        var report=AsaCompare.Scan(game,steam,CancellationToken.None);
        var selected=AsaCatalog.Pick(game.Depots.Select(d=>d.Id));
        var owned=selected.Items.Select(p=>{
            var dep=game.Depots.Single(d=>d.Id==p.Depot);
            using var input=SingleFile.OpenStable(System.IO.Path.Combine(steam,"depotcache",$"{dep.Id}_{dep.Manifest}.manifest"));
            var man=SteamKit2.DepotManifest.Deserialize(input);
            return new Entitlement(new(p,dep.Manifest,dep.Size,(long)man.TotalCompressedSize,"public"),man);
        }).ToArray();
        var plan=TransferPlan.BuildPlan(selected,new(game.Build,owned.Select(p=>p.Source).ToArray(),AsaInstall.Id),owned);
        Console.WriteLine($"actual layout: {plan.Files.Length} files / {plan.Logical} bytes / wire {plan.OnWire}");
        foreach(var p in plan.Files.Where(f=>AsaWrite.Large(f.Name,f.Length))){
            var zeros=p.Chunks.GroupBy(c=>c.UncompressedLength).Sum(group=>{
                byte[] expected=System.Security.Cryptography.SHA1.HashData(new byte[group.Key]);
                return group.Where(c=>expected.SequenceEqual(c.ChunkID!)).Sum(c=>(long)c.UncompressedLength);
            });
            Console.WriteLine($"{System.IO.Path.GetFileName(p.Name)} / size {p.Length} / all-zero chunk bytes {zeros}");
        }
        Console.WriteLine($"build={game.Build} ready={game.Ready} drive={game.Lib.Short} staging={game.Stage} files={report.Packages.Length}");
        foreach(var p in report.Parts)
            Console.WriteLine($"{p.Depot.Map??p.Depot.Id.ToString()} size={p.Depot.Size} changed={p.Changed} files={p.Files}");
        var list=AsaFiles.Inspect(report,CancellationToken.None);
        Console.WriteLine($"detected={list.Files.Length} saved={list.Saved}");
        foreach(var action in Enum.GetValues<AsaAction>()){
            var rows=list.Select(action);
            Console.WriteLine($"{action}: {rows.Length} / {rows.Sum(x=>x.Size)}");
        }
        game.CheckIdle(libs);Console.WriteLine("No current Steam writes detected");
        var scenario=report.Plan(report.Maps.Select(x=>x.Depot.Id).ToHashSet());
        Console.WriteLine($"all changes={report.Changed} / {report.Parts.Sum(p=>p.Files)} files, {scenario}");
    }
}
