using System.IO;
using System.Globalization;
using ArkLite;
using SteamKit2;
internal static partial class Program
{
    static Entitlement[] LocalManifests(string steam)
    {
        var libs=SteamFiles.Libraries(steam);
        var found=libs.Select(Installed.Read).First(x=>x?.Complete==true)!;
        var result=new List<Entitlement>();
        foreach(var pair in found.Depots.Where(x=>Catalog.Packs.Any(y=>y.Depot==x.Key))) {
            string source=Path.Combine(steam,"depotcache",$"{pair.Key}_{pair.Value}.manifest");
            using var read=File.OpenRead(source);
            var m=DepotManifest.Deserialize(read);
            result.Add(new(new(Catalog.ById(pair.Key),pair.Value,(long)m.TotalUncompressedSize,(long)m.TotalCompressedSize,found.BranchId),m));
        }
        return result.ToArray();
    }
    static void Inspect(string steam)
    {
        var infos=LocalManifests(steam);
        var list=infos.SelectMany(x=>x.Manifest.Files!).ToList();
        foreach(var flags in list.GroupBy(f=>f.Flags))Console.WriteLine($"{flags.Key} {flags.Count()} {flags.First().FileName}");
        foreach(var f in list) {
            try{ PathRules.CheckRelative(f.FileName); }catch{Console.WriteLine("invalid "+f.FileName);break;}
        }
        var files=list.Where(f=>!f.Flags.HasFlag(EDepotFileFlag.Directory)).ToArray();
        Console.WriteLine("Files "+files.Length+" nohash "+files.Count(f=>f.FileHash?.Length!=20)+" empty "+files.Count(f=>f.TotalSize==0)+" size "+files.Sum(f=>(long)f.TotalSize));
        var dups=files.GroupBy(x=>x.FileName,StringComparer.OrdinalIgnoreCase).Where(g=>g.Count()>1).ToList();
        Console.WriteLine("Duplicates "+dups.Count+" different "+dups.Count(g=>g.Select(x=>Convert.ToHexString(x.FileHash!)).Distinct().Count()>1));
        foreach(var x in dups.Take(4))Console.WriteLine(x.Key);
        Console.WriteLine("max "+files.Max(x=>x.TotalSize)+" maxchunk "+files.SelectMany(x=>x.Chunks).Max(x=>x.UncompressedLength));
        Console.WriteLine("FileCount eligible "+files.Count(f=>PathRules.Eligible(f.FileName,(long)f.TotalSize)));
        Console.WriteLine("Max path "+files.Max(f=>f.FileName.Length)+" case size "+files.Where(l=>l.FileName.Contains("Saved",StringComparison.OrdinalIgnoreCase)).Count());
        Console.WriteLine("Config files "+files.Where(x=>x.FileName.Contains(@"\Config\",StringComparison.OrdinalIgnoreCase)).Count());
        Console.WriteLine("Saved prefix? "+files.Count(x=>x.FileName.StartsWith(@"ShooterGame\Saved\",StringComparison.OrdinalIgnoreCase)));
        var selection=new Selection(Branch.PreAquatica,PackMode.Max,infos.Select(x=>x.Source.Pack.Depot).ToArray());
        var ordered=selection.Items.Select(p=>infos.Single(e=>e.Source.Pack.Depot==p.Depot)).ToArray();
        var plan=TransferPlan.BuildPlan(selection,new(19239750,ordered.Select(x=>x.Source).ToArray()),ordered);
        Console.WriteLine("Transfer plan "+plan.Logical+" "+plan.OnWire+" "+plan.Expect);
        foreach(var f in plan.Files.Where(z=>z.Length==0))Console.WriteLine("zero "+Convert.ToHexString(f.Digest));
        Console.WriteLine("Memory "+GC.GetTotalMemory(false));
    }
}
