using ArkLite;
using ArkLite.Delta;
using SteamKit2;
using System.IO;
using System.Diagnostics;

internal static partial class Program
{
    static (AsaInstall Game,TransferPlan Before,TransferPlan Latest) History27(string client)
    {
        var game=AsaInstall.Find(SteamFiles.Libraries(client))??throw new IOException("No ASA");
        if(!game.Ready)throw new IOException("ASA must be idle for this read-only test.");
        var latest=PatchIndex.Installed(client,game,default);
        var prior=new List<Entitlement>();
        foreach(var p in latest.Depots){
            uint id=p.Pack.Depot;
            var current=Path.Combine(client,"depotcache",$"{id}_{p.Gid}.manifest");
            var old=Directory.EnumerateFiles(Path.GetDirectoryName(current)!,$"{id}_*.manifest")
                .Where(x=>File.GetLastWriteTimeUtc(x)<File.GetLastWriteTimeUtc(current)).MaxBy(File.GetLastWriteTimeUtc)??throw new IOException("No prior version");
            PathRules.CheckNoLinks(old);
            using var f=SingleFile.OpenStable(old);
            var m=DepotManifest.Deserialize(f);
            prior.Add(new(new(p.Pack,m.ManifestGID,(long)m.TotalUncompressedSize,(long)m.TotalCompressedSize,"public"),m));
        }
        // Only the current build ID is present in the ACF. The older ID here is a fixture label.
        var before=TransferPlan.BuildPlan(latest.Selection,new(1,prior.Select(x=>x.Source).ToArray(),AsaInstall.Id),prior.ToArray());
        return(game,before,latest);
    }
    static void Read27(string root,string steam)
    {
        var time=Stopwatch.StartNew();
        var (game,before,latest)=History27(steam);
        Console.WriteLine($"Current Steam build {latest.Build}, {latest.Files.Length} files, {latest.Logical} B. Earlier depot list {before.Logical} B.");
        string tmp=Fixture(root);
        try{
            string path=Path.Combine(tmp,"index.bin");
            var digest=PatchIndex.Save(path,latest);
            Assert(PatchIndex.Id(PatchIndex.Read(path,digest))==digest,"round-trip of all cached ASA chunk metadata");
            Console.WriteLine($"Local index {new FileInfo(path).Length} B");
            var patch=PatchSet.Compare(before,latest,x=>x.Length);
            Console.WriteLine($"Estimate with fully allocated originals. Files {patch.Changes.Length}, patch in windows {patch.Changes.Count(x=>x.Delta!=null)}. Logical {patch.Logical} B, reuse {patch.Reuse} B, wire {patch.Network} B, peak {patch.Peak} B, including reserve {patch.Recommended} B.");
            long pieces=0,writes=0;
            foreach(var edit in patch.Changes){
                Console.WriteLine($"{edit.Name} | network {edit.Network} | retained {edit.Retained} | temporary {edit.Transient} | moved {edit.Delta?.Moved??0} | fixed {edit.Delta?.Fixed??0}");
                if(edit.Delta is {} delta){var result=RouteCheck.Verify(delta);pieces+=result.Pieces;writes+=result.Copied;}
            }
            Console.WriteLine($"PASS routes forward + reverse {pieces} pieces. Forward write {writes} bytes. Time {time.Elapsed}.");
        }finally{EndFixture(root,tmp);}
    }
}
