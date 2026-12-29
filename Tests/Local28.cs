using ArkLite;
using System.Diagnostics;
using System.Reflection;
using System.IO;

internal static partial class Program
{
    // Optional desktop preview using only the two installations' real manifests
    // and size metadata. No settings, contacts, saved world names or log entries
    // enter a screenshot. Never call the production window constructor or Save.
    static void Local28(string steam,bool classic)
    {
        if(Path.GetPathRoot(Environment.CurrentDirectory)=="C:\\"||
            Environment.CurrentDirectory.Split('\\').Any(x=>x.Equals("steamapps",StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Choose a scratch directory outside Steam and C.");
        var libs=SteamFiles.Libraries(steam);
        var ase=libs.Select(Installed.Read).FirstOrDefault(x=>x is {Complete:true})??throw new IOException("Evolved unavailable");
        var asa=AsaInstall.Find(libs)??throw new IOException("Ascended unavailable");
        void Idle(){
            var running=GameActivity.Read();
            if(running.Ascended||running.Evolved||!asa.Ready||asa.Lib.IsTransferring||ase.Lib.IsTransferring||
                ArkLite.Delta.PatchLedger.Pending(asa.Lib)||AsaInstall.Read(asa.Lib)?.Mark!=asa.Mark||
                Installed.Read(ase.Lib)?.Mark!=ase.Mark)throw new IOException("Read only when idle");
        }
        SpaceReport Measure(string title,string root){
            Idle();
            using var meter=new Job(_=>{});
            var clock=Stopwatch.StartNew();
            var report=SpaceReport.Read(root,meter,true);
            Idle();
            Console.WriteLine($"{title} · {report.Files} files · {report.Plain} plain · {report.OnDisk} allocated · {report.Saved} saved · {report.Percent:F3}% · {report.Skipped} skipped · {clock.Elapsed.TotalSeconds:F2}s");
            Assert(report.Files>0&&report.Skipped==0&&report.Groups.Sum(g=>g.Bytes)==report.OnDisk,title+" complete folder inventory");
            return report;
        }
        var evolved=Measure("Evolved",ase.Lib.Game);
        var ascended=Measure("Ascended",asa.Root);
        L.Select("ru");
        var app=ArkLite.Program.CreateApp();
        const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
        var shell=new Launcher(true);
        void Value(string field,object? value)=>typeof(Launcher).GetField(field,flags)!.SetValue(shell,value);
        foreach(bool game in new[]{false,true}){
            string edition=game?"Ascended":"Evolved";
            foreach(bool compact in new[]{false,true}){
                shell.Example(34);
                Value("installed",ase);Value("library",ase.Lib);Value("client",steam);
                Value("style",new LauncherStyle(Ascended:game,Compact:compact));
                Value("classic",classic);Value("measured",null);
                Value("lastInventory",new DiskLog([DiskPoint.From(evolved,DateTime.UtcNow) with{Build=ase.Build}]));
                Value("deskGame",asa);Value("asaMeasured",ascended);
                typeof(Launcher).GetMethod("Draw",flags)!.Invoke(shell,null);
                var path=edition+(compact?"-compact":"")+".png";
                Snap(shell.Page,(int)Ui.W,(int)shell.Page.Height,path);
                var text=Children<System.Windows.Controls.TextBlock>(shell.Page).Select(t=>t.Text).ToArray();
                Assert(text.Contains(L.S("Играть"))&&text.Contains(edition),"ready "+path);
                if(!compact){
                    var size=Catalog.SimpleSize((game?ascended:evolved).OnDisk);
                    Assert(text.Contains(size)&&text.Contains(L.S("На диске")),"actual measurement "+path);
                }
            }
        }
        Idle();
        app.Shutdown();
        Console.WriteLine($"PASS {checks} read-only disk and home screen checks");
    }
}
