using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using ArkLite;
using ArkLite.Delta;
using SteamKit2;

internal static partial class Program
{
    // Work exclusively on copies with dummy owner and an unlaunchable executable.
    // Never invoke Publish, authorize a download or modify the original ACF.
    static void Metadata27(string root,string client)
    {
        var installed=AsaInstall.Find(SteamFiles.Libraries(client))??throw new IOException("No local installation");
        var actual=PatchLedger.Digest(installed.Lib.Acf);
        var before=PatchIndex.Installed(client,installed,default);
        var after=before with {Build=checked(before.Build+1)};
        var plan=PatchSet.Compare(before,after,p=>p.Length);
        Assert(plan.Changes.Length==0,"metadata-only simulation");
        var fixture=Fixture(root);
        try{
            var lib=new Library(fixture,AsaInstall.Id);
            Assert(lib.Root!=installed.Lib.Root&&!lib.Root.StartsWith(installed.Lib.Root,StringComparison.OrdinalIgnoreCase),"detached copy");
            Directory.CreateDirectory(Path.Combine(lib.Game,AsaInstall.Packages));
            string placeholder=Path.Combine(lib.Game,AsaCatalog.Exe);
            Directory.CreateDirectory(Path.GetDirectoryName(placeholder)!);
            File.WriteAllText(placeholder,"test record only");
            var input=File.ReadAllText(installed.Lib.Acf);
            var expression=new Regex("(\"LastOwner\"\\s+\")[0-9]+(\")",RegexOptions.CultureInvariant);
            if(expression.Matches(input).Count!=1)throw new InvalidDataException("owner entry not found");
            File.WriteAllText(lib.Acf,expression.Replace(input,m=>m.Groups[1].Value+Case27.Owner+m.Groups[2].Value));
            var copy=AsaInstall.Read(lib)??throw new InvalidDataException();
            Assert(copy.Ready&&copy.Mark==installed.Mark,"clone agrees with actual build, maps and counters");
            var kv=SteamFiles.ReadKv(lib.Acf);
            var marker=PatchLedger.Digest(lib.Acf);
            using(var book=PatchLedger.Begin(lib,plan,marker)){
                byte[] next=PatchCommit.Updated(book,Case27.Owner);
                var converted=KeyValue.LoadFromString(Encoding.UTF8.GetString(next).TrimStart('\uFEFF'))!;
                Assert(converted["buildid"].AsUnsignedInteger()==after.Build&&converted["TargetBuildID"].AsUnsignedInteger()==after.Build,"new build counters");
                static bool Equal(KeyValue a,KeyValue b)=>a.Name==b.Name&&a.Value==b.Value&&a.Children.Count==b.Children.Count&&
                    a.Children.Zip(b.Children).All(t=>Equal(t.First,t.Second));
                foreach(var key in kv.Children){
                    if(key.Name is "buildid" or "TargetBuildID" or "BytesToStage" or "BytesStaged" or "BytesToDownload" or "BytesDownloaded" or "LastUpdated")continue;
                    Assert(Equal(key,converted[key.Name!]),"unrelated metadata preserved");
                }
                Assert(PatchLedger.Digest(lib.Acf)==marker,"no commit");
            }
            using(var reopened=PatchLedger.Open(lib))
            using(var job=new Job(_=>{}))new PatchTransaction(reopened,job,()=>{}).Undo();
            Assert(!PatchLedger.Pending(lib)&&PatchLedger.Digest(lib.Acf)==marker,"unstarted recovery completed");
            Assert(PatchLedger.Digest(installed.Lib.Acf)==actual,"original unchanged");
            Console.WriteLine($"PASS metadata mirror, {checks} checks. {before.Files.Length} files, {before.Depots.Length} depots. No data writes in Steam.");
        }finally{EndFixture(root,fixture);}
    }
}
