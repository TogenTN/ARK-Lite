using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using ArkLite;
using ArkLite.Delta;

internal static partial class Program
{
    // Opt-in, read-only. No authentication, updates, writes or GUI preferences.
    static void Performance27(string kind,string client,int runs)
    {
        if(runs is <1 or >50)throw new ArgumentOutOfRangeException(nameof(runs));
        using var process=Process.GetCurrentProcess();
        Console.WriteLine($"perf27 {kind} {ReleaseNumber.Current.Tag} cpu={Environment.ProcessorCount}");
        int sample=0;
        T Time<T>(string label,Func<T> read){
            long memory=GC.GetTotalAllocatedBytes(true);
            var start=process.TotalProcessorTime;
            var clock=Stopwatch.StartNew();
            var value=read();
            clock.Stop();
            var cpu=process.TotalProcessorTime-start;
            memory=GC.GetTotalAllocatedBytes(true)-memory;
            process.Refresh();
            Console.WriteLine(FormattableString.Invariant($"time {label} run={sample} ms={clock.Elapsed.TotalMilliseconds:F2} cpu={cpu.TotalMilliseconds:F1} alloc={memory} peak={process.PeakWorkingSet64}"));
            return value;
        }
        string? fingerprint=null;
        void Same(Action<BinaryWriter> data){
            using var sha=SHA256.Create();
            using var stream=new CryptoStream(Stream.Null,sha,CryptoStreamMode.Write);
            using var w=new BinaryWriter(stream,Encoding.UTF8,true);
            data(w);w.Flush();stream.FlushFinalBlock();
            string hash=Convert.ToHexString(sha.Hash!);
            Console.WriteLine($"digest {hash}");
            Assert((fingerprint??=hash)==hash,"unstable results");
        }
        if(kind=="ui"){
            sample=1;
            Launcher? ui=null;
            int Frame(int page){
                ui!.Example(page);
                ui.Page.Measure(new Size(Ui.W,Ui.H));
                ui.Page.Arrange(new Rect(0,0,Ui.W,Ui.H));ui.Page.UpdateLayout();
                return ui.Page.Children.Count;
            }
            var app=Time("first-layout",()=>{
                var a=ArkLite.Program.CreateApp();
                ui=new Launcher(true);Frame(34);return a;
            });
            for(;sample<=runs;sample++)
                Time("layout-20",()=>Enumerable.Range(0,20).Sum(i=>Frame((i%5) switch{0=>34,1=>37,2=>169,3=>33,_=>5})));
            app.Shutdown();return;
        }
        if(!Path.IsPathFullyQualified(client)||!Directory.Exists(Path.Combine(client,"steamapps")))throw new ArgumentException("Steam directory");
        if(kind=="index"){
            var game=AsaInstall.Find(SteamFiles.Libraries(client))??throw new InvalidDataException();
            for(sample=1;sample<=runs;sample++){
                var plan=Time("index",()=>PatchIndex.Installed(client,game,default));
                if(!PatchIndex.Matches(plan,game))throw new InvalidDataException();
                if(sample==runs)Console.WriteLine("digest "+PatchIndex.Id(plan));
            }
            return;
        }
        for(sample=1;sample<=runs;sample++){
            if(kind is "ase" or "journal"){
                var game=SteamFiles.Libraries(client).Select(Installed.Read).First(i=>i?.Complete==true)!;
                if(kind=="journal"){
                    var notes=new Dictionary<string,Claim>(StringComparer.OrdinalIgnoreCase);
                    var log=Time("journal",()=>Journal.ReadPath(game.Lib.Journal,notes));
                    Console.WriteLine($"claims={log.Count} notes={notes.Count}");continue;
                }
                using var job=new Job(_=>{});
                var scan=Time("scan",()=>Maintenance.Analyze(game,job));
                var totals=Time("totals",()=>(scan.Files.Count,scan.Inaccessible,scan.Used,scan.Saved,scan.Owned,scan.RestoreNeed,scan.PackedBytes,scan.ToPack,scan.NoSavings.Count,scan.Remaining(PackMode.Fast),scan.Processed(PackMode.Fast)));
                Console.WriteLine("summary "+totals);
                Time("modes",()=>{
                    long total=0;
                    for(int i=0;i<4;i++){
                        var mode=(PackMode)i;
                        total+=scan.Saved+scan.Processed(mode)+scan.Remaining(mode)+scan.Used+scan.Owned;
                        total+=CompressionScope.Create(scan,false,mode).Total;
                    }
                    return total;
                });
                Same(w=>{
                    foreach(var f in scan.Files){
                        w.Write(f.Relative);w.Write(f.Length);w.Write(f.Disk);w.Write((int?)f.Packed??-1);
                        w.Write(f.Owner?.Id??"");w.Write((int?)f.Owner?.Mode??-1);
                        w.Write(scan.NoSavings.TryGetValue(f.Relative,out var m)?(int)m:-1);
                    }
                });
            }else if(kind is "asa" or "patch"){
                var game=Time("find",()=>AsaInstall.Find(SteamFiles.Libraries(client)))??throw new InvalidDataException();
                var report=Time("manifest",()=>AsaCompare.Scan(game,client,default));
                var files=Time("inspect",()=>AsaFiles.Inspect(report,default));
                var mods=Time("mods",()=>AsaModList.Read(game,default));
                Console.WriteLine($"parts={report.Parts.Length} packages={report.Packages.Length} changed={report.Changed} files={files.Files.Length} saved={files.Saved} mods={mods.Items.Length}");
                Same(w=>{
                    foreach(var p in report.Parts){w.Write(p.Depot.Id);w.Write(p.Changed??-1);w.Write(p.Files);}
                    foreach(var p in report.Packages){w.Write(p.Name);w.Write(p.Length);w.Write(p.Depot);w.Write(p.Hash);}
                    foreach(var f in files.Files){w.Write(f.Relative);w.Write(f.Size);w.Write(f.Disk);w.Write(f.Owned);w.Write(f.Eligible);}
                });
                if(kind=="patch"){
                    var installed=Time("index",()=>PatchIndex.Installed(client,game,default));
                    Console.WriteLine($"files={installed.Files.Length} chunks={installed.Files.Sum(f=>f.Chunks.Length)}");
                    if(report.Changed>0)Console.WriteLine(Time("estimate",()=>AsaAudit.Estimate(report,client,default)));
                }
            }else throw new ArgumentException("ase | journal | asa | patch | ui | index");
        }
    }
}
