using ArkLite;
using System.IO;
using System.Security.Cryptography;
using SteamKit2;

internal static partial class Program {
    [STAThread]
    static int Main(string[] args) {
        try {
            if(Path.GetFileName(Environment.ProcessPath)=="ArkAscendedServer.exe"&&Environment.GetEnvironmentVariable(CheckMarker)!=null)
                return HostStub27(args).GetAwaiter().GetResult();
            var root = Path.GetFullPath("trial");
            Directory.CreateDirectory(root);
            if(args is ["perf27",var scenario27,var folder27,var runs27]){Performance27(scenario27,folder27,int.Parse(runs27));return 0;}
            if(args.FirstOrDefault()=="pack-speed27"){PackSpeed27(root,args).GetAwaiter().GetResult();return 0;}
            if(args is ["local28",var client28,var background28]&&background28 is "rex" or "dawn"){
                Local28(client28,background28=="rex");return 0;
            }
            if(args is ["tray28"]){Tray28();return 0;}
            if(args is ["save28"]){SaveOnStop28(root).GetAwaiter().GetResult();return 0;}
            if(args is ["help28"]){HelpAndHost28();return 0;}
            if(args is ["studio28"]){Studio28(root);return 0;}
            if(args is ["fast27"]){FastChecks27(root);return 0;}
            if(args is ["hash-speed27"]){HashSpeed27(root).GetAwaiter().GetResult();return 0;}
            if(args.Length is 1 or 2&&args[0]=="compat27"){Compatibility27(root,args.ElementAtOrDefault(1));return 0;}
            if(args is ["auto27"]){Auto27(root);return 0;}
            if(args is ["auto-cycle27"]){AutoCycle27(root).GetAwaiter().GetResult();return 0;}
            if(args is ["auto-flow27"]){AutoFlow27(root).GetAwaiter().GetResult();return 0;}
            if(args is ["auto-public27",var client27]){AutoMirror27(root,client27,true);return 0;}
            if(args is ["auto-mirror27",var steamFolder]){AutoMirror27(root,steamFolder);return 0;}
            if(args.FirstOrDefault()=="host27"){Host27(root).GetAwaiter().GetResult();return 0;}
            if(args.FirstOrDefault()=="partial27"){Partial27(root).GetAwaiter().GetResult();return 0;}
            if(args.FirstOrDefault()=="asa27"){Asa27(root);return 0;}
            if(args.FirstOrDefault()=="safety27"){Safety27(root);return 0;}
            if(args.FirstOrDefault()=="sparse27"){Sparse27(root);return 0;}
            if(args.Length==2&&args[0]=="metadata27"){Metadata27(root,args[1]);return 0;}
            if(args.Length==2&&args[0]=="worlds27"){Worlds27(root,args[1]);return 0;}
            if(args.Length==2&&args[0] is "compress27" or "survey27"){Compress27(root,args[1],args[0]=="survey27");return 0;}
            if(args.Length==2&&args[0]=="packed27"){Copy27(root,args[1],false,true);return 0;}
            if(args.Length==2&&args[0]=="auto-packed27"){Copy27(root,args[1],false,true,automatic:true);return 0;}
            if(args.Length==2&&args[0]=="full27"){Copy27(root,args[1],false,full:true);return 0;}
            if(args.Length==2&&args[0]=="refresh27"){Copy27(root,args[1],false,refresh:true);return 0;}
            if(args.Length==2&&args[0] is "inventory27" or "verify27"){Inspect27(args[1],args[0]=="verify27");return 0;}
            if(args.Length==2&&args[0] is "copy27" or "model27"){Copy27(root,args[1],args[0]=="model27");return 0;}
            if(args.FirstOrDefault()=="crash27"){Crash27(root);return 0;}
            if(args.Length==4&&args[0]=="worker27"){Worker27(root,args);return 1;}
            if(args.FirstOrDefault()=="patch27"){Patch27(root);return 0;}
            if(args.Length==2&&args[0]=="read27"){Read27(root,args[1]);return 0;}
            if(args.FirstOrDefault()=="package24"){CheckPackageFile(root,args[1],args[2],args[3]);return 0;}
            if(args.FirstOrDefault()=="feed24"){
                var item=GitHubFiles.Latest(CancellationToken.None).GetAwaiter().GetResult()??throw new InvalidDataException("No matching GitHub package");
                Console.WriteLine($"{item.Number.Tag} {item.Zip.Hash} {item.Zip.Size}");return 0;
            }
            if(args.FirstOrDefault()=="asa-public26"){PublicAsa26().GetAwaiter().GetResult();return 0;}
            if(args.Length==2&&args[0]=="asa-sparse26"){AsaProbe26(root,args[1]).GetAwaiter().GetResult();return 0;}
            if(args.Length==2&&args[0]=="asa-probe26"){StreamProbe26(root,args[1]);return 0;}
            if(args.Length==2&&args[0]=="asa-replay26"){Replay26(root,args[1]).GetAwaiter().GetResult();return 0;}
            if(args.Length==2&&args[0]=="asa-read26"){ReadAsa26(args[1]);return 0;}
            if(args.Length==2&&args[0]=="asa-large26"){Large26(root,args[1]);return 0;}
            if(args.Length==2&&args[0]=="asa-trial26"){Trial26(root,args[1]);return 0;}
            if(args.FirstOrDefault()=="suite26"){Check26(root);return 0;}
            if(args.FirstOrDefault()=="asa26"){SuiteAsa26(root).GetAwaiter().GetResult();return 0;}
            if(args.FirstOrDefault()=="login26"){LoginChecks(root);return 0;}
            if(args.FirstOrDefault()=="room26"){CheckSpace26(root).GetAwaiter().GetResult();return 0;}
            if(args.FirstOrDefault()=="suite25"){Check25(root);return 0;}
            if(args.FirstOrDefault()=="suite24"){Check24(root);return 0;}
            if(args.FirstOrDefault()=="suite23"){PlanChecks23(root).GetAwaiter().GetResult();return 0;}
            if(args.FirstOrDefault()=="speed23"){Speed23(root,args).GetAwaiter().GetResult();return 0;}
            if(args.FirstOrDefault()=="find26"){
                foreach(string words in new[]{"Structures Plus",""}){
                    var items=SteamSession.SearchWorkshop(words,1,CancellationToken.None).GetAwaiter().GetResult();
                    Console.WriteLine("Search "+words+" results="+items.Length);
                    foreach(var mod in items.Take(3))Console.WriteLine(mod.Id+" "+mod.Title+" "+mod.Size+" / "+mod.Followers);
                    Assert(items.Length>0&&items.All(m=>m.Acceptable),"public Workshop search");
                }
                return 0;
            }
            if(args.FirstOrDefault()=="modmeta"){
                var info=SteamSession.DescribeModsAsync([731604991UL],CancellationToken.None).GetAwaiter().GetResult();
                Assert(info.TryGetValue(731604991UL,out var mod)&&mod.Found&&mod.App==346110&&mod.Title.Length>0,"public workshop");
                Console.WriteLine("PASS Workshop meta app "+mod!.App+" mod "+mod.Id+" title "+mod.Title+" bytes "+mod.Size);
                return 0;
            }
            if(args.FirstOrDefault()=="suite22"){Friends22(root);return 0;}
            if(args.FirstOrDefault()=="suite21"){Check21(root).GetAwaiter().GetResult();return 0;}
            if(args.FirstOrDefault()=="read21"){RealRead21(args[1]);return 0;}
            if(args.FirstOrDefault()=="loop"){NetworkSample().GetAwaiter().GetResult();return 0;}
            if(args.FirstOrDefault()=="tools"){ToolsSuite(root);return 0;}
            if(args.FirstOrDefault()=="suite2"){Suite2(root);return 0;}
            if(args.FirstOrDefault()=="readonly2"){ReadOnlyData(args[1]);return 0;}
            if(args.FirstOrDefault()=="improvements"){Improvements(root).GetAwaiter().GetResult();return 0;}
            if(args.FirstOrDefault()=="index"){CheckIndex(root);return 0;}
            if(args.FirstOrDefault()=="benchmark"){Benchmark(root,int.Parse(args.ElementAtOrDefault(1)??"3"));return 0;}
            if(args.FirstOrDefault()=="server"){ProbeServer().GetAwaiter().GetResult();return 0;}
            if(args.FirstOrDefault()=="lang"){LanguageTests(args.Skip(1).ToArray());return 0;}
            if(args.FirstOrDefault()=="ui"){ExerciseScreen();return 0;}
            if(args.FirstOrDefault()=="handshake"){CheckHandshake().GetAwaiter().GetResult();return 0;}
            if(args is ["snap28",var lang28,..var screens]){
                var app=ArkLite.Program.CreateApp();L.Select(lang28);
                var ui=new Launcher(true);
                foreach(string t in screens){
                    ui.Example(int.Parse(t));Snap(ui.Page,(int)Ui.W,(int)ui.Page.Height,"snap-"+lang28+t+".png");
                }
                app.Shutdown();return 0;
            }
            if(args is ["news28"]){
                foreach(uint id in new[]{Catalog.App,AsaInstall.Id}){
                    var feed=NewsFeed.Fetch(id,default).GetAwaiter().GetResult();
                    Assert(feed.Length>0&&feed.All(x=>x.Id!=0&&x.Title.Length>0),"Steam feed");
                    Console.WriteLine($"Steam · {id} · {feed.Length} announcements · latest {feed[0].Stamp:yyyy-MM-dd}");
                }
                return 0;
            }
            if(args.FirstOrDefault()=="preview"){Preview();return 0;}
            if(args.FirstOrDefault()=="scenario"){Scenario(root,args.ElementAtOrDefault(1)).GetAwaiter().GetResult();return 0;}
            if(args.FirstOrDefault()=="disk24"){
                using var job=new Job(_=>{});
                var report=SpaceReport.Read(Path.GetFullPath(args[1]),job);
                Console.WriteLine($"{report} Saved {report.Saved} ({report.Percent:F2}%)");
                foreach(var row in report.Groups)Console.WriteLine(row);
                Assert(report.Groups.Sum(g=>g.Bytes)==report.OnDisk && report.Groups.Sum(g=>g.Files)==report.Files,"Category totals");
                return 0;
            }
            if(args.FirstOrDefault()=="analyze") {
                var app=SteamFiles.Libraries(SteamFiles.Root()).Select(Installed.Read).First(i=>i?.Complete==true)!;
                using var job=new Job(_=>{});
                var scan=Maintenance.Analyze(app,job);
                Console.WriteLine($"Analyze: {scan.Files.Count} files, eligible {scan.ToPack}, used {scan.Used}, saved {scan.Saved}, skipped {scan.Inaccessible}, owned {scan.Owned}");
                return 0;
            }
            if(args.FirstOrDefault()=="inventory"){Inspect(args[1]);return 0;}
            if(args.FirstOrDefault()=="public") { CheckPublic().GetAwaiter().GetResult(); return 0; }
            if(args.FirstOrDefault()=="detect") {
                var client=SteamFiles.Root();Console.WriteLine(client??"No Steam");
                foreach(var lib in SteamFiles.Libraries(client)) {
                    var installed=Installed.Read(lib);Console.WriteLine($"{lib.Signature} {installed?.BranchId} {installed?.Version} {installed?.Complete} {lib.IsTransferring} {installed?.Depots.Count}");
                }
                Console.WriteLine(string.Join(",",Enum.GetNames<EDepotFileFlag>()));
                foreach(var p in typeof(SteamKit2.Authentication.QrAuthSession).GetProperties()) Console.WriteLine(p.Name+":"+p.PropertyType.Name);
                foreach(var p in typeof(SteamKit2.CDN.Client).GetMethods().Where(x=>x.Name.StartsWith("Download")))Console.WriteLine(p);
                return 0;
            }
            if(args.Length>0 && args[0]=="sample") {Sample(args[1],root,int.Parse(args[2]));return 0;}
            if(args.Length>0 && args[0]=="manifest")
            {
                using var data=File.OpenRead(args[1]);
                var m=DepotManifest.Deserialize(data);
                Console.WriteLine($"{m.DepotID} / {m.ManifestGID} Files={m.Files?.Count} U={m.TotalUncompressedSize} D={m.TotalCompressedSize} encrypted={m.FilenamesEncrypted}");
                if(!m.FilenamesEncrypted) {
                    foreach(var g in m.Files!.GroupBy(f=>Path.GetExtension(f.FileName).ToLowerInvariant()).OrderByDescending(g=>g.Sum(f=>(long)f.TotalSize)).Take(15))
                        Console.WriteLine($"{g.Key} : {g.Count()}   {g.Sum(f=>(long)f.TotalSize):N0}   {g.Max(f=>f.TotalSize):N0}");
                    foreach(var g in m.Files!.GroupBy(f=>string.Join("/",f.FileName.Split('\\','/').Take(2))).OrderByDescending(g=>g.Sum(f=>(long)f.TotalSize)).Take(12))
                        Console.WriteLine($"{g.Key} : {g.Count()}   {g.Sum(f=>(long)f.TotalSize):N0}");
                    Console.WriteLine("Dirs="+m.Files!.Count(f=>f.Flags.HasFlag(EDepotFileFlag.Directory))+" null names="+m.Files!.Count(f=>string.IsNullOrEmpty(f.FileName)));
                }
                return 0;
            }
            foreach(var kind in new[]{PackMode.Fast, PackMode.Balanced,PackMode.Dense,PackMode.Max}) {
                string f=Path.Combine(root,"storage-"+Guid.NewGuid().ToString("N")+".dat");
                var contents=new byte[1<<20];new Random(12).NextBytes(contents.AsSpan(0,50000));
                File.WriteAllBytes(f,contents);
                using(var stream=File.Open(f,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                    Storage.EnsureLocation(stream.SafeFileHandle,f);
                    Console.WriteLine($"{Storage.Identify(stream.SafeFileHandle)} mode={Storage.Mode(f)} attr={File.GetAttributes(f)} alloc={Storage.Allocated(f)}");
                    Console.WriteLine("pack "+Storage.Pack(stream.SafeFileHandle,kind));
                    Console.WriteLine($"{Storage.Identify(stream.SafeFileHandle)} mode={Storage.Mode(f)} attr={File.GetAttributes(f)} alloc={Storage.Allocated(f)}");
                }
                if(Storage.Mode(f)!=kind || !File.ReadAllBytes(f).SequenceEqual(contents)) throw new Exception("read mismatch");
                using(var stream=File.Open(f,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                    Console.WriteLine("Prior to restore: "+Storage.Mode(f));
                    Storage.Restore(stream.SafeFileHandle);
                    Console.WriteLine($"{Storage.Identify(stream.SafeFileHandle)} mode={Storage.Mode(f)} attr={File.GetAttributes(f)} alloc={Storage.Allocated(f)}");
                }
                if(Storage.Mode(f)!=null || !File.ReadAllBytes(f).SequenceEqual(contents)) throw new Exception("restore mismatch");
                File.Delete(f);
            }
            return 0;
        } catch(Exception e) {Console.WriteLine(e);return 1;}
    }
}
