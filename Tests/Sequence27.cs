using ArkLite;
using ArkLite.Delta;
using System.IO;

internal static partial class Program
{
    // Exercise the second and subsequent updates without relying on Steam's depot
    // cache. Mix changed map packages, whole game builds and metadata-only releases.
    static void Sequence27(string root)
    {
        using var x=new Case27(root);
        using var job=new Job(_=>{});
        var lib=x.Lib;
        var a=x.Set.Before;
        var b=x.Set.After;
        string sentinel=x.FileName(@"ShooterGame\Binaries\Win64\ShooterGame\Mods\83374\123_456\Local.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(sentinel)!);
        File.WriteAllText(sentinel,"client mod data");
        Directory.CreateDirectory(lib.Work);
        PatchIndex.SaveCurrent(lib,a);
        var local=a;
        int releases=0;
        void Verified(TransferPlan expected)
        {
            var installed=AsaInstall.Read(lib)??throw new Exception("game lost");
            Assert(installed.Ready&&PatchIndex.Matches(expected,installed),"detached Steam record post-update");
            var index=PatchIndex.Installed(root,installed,default);
            Assert(PatchIndex.Id(index)==PatchIndex.Id(expected),"reused most recent inventory without Steam");
            Assert(!PatchIndex.Available(new(index.Build,index.Depots,AsaInstall.Id),installed),"already up to date");
            Assert(!PatchLedger.Pending(lib)&&!AsaDelivery.Pending(lib),"no recovery after success");
            Assert(File.ReadAllText(x.FileName(Case27.Guard))=="keep"&&File.ReadAllText(sentinel)=="client mod data","world and mod still present");
            Assert(!Directory.Exists(lib.For(Catalog.App).Game)&&!File.Exists(lib.For(Catalog.App).Acf),"did not create an ASE game");
            var result=AsaAudit.Check(installed,index,job);
            Assert(result.Failed.Length==0&&result.Checked==expected.Files.Length&&result.Bytes==expected.Logical,"independent audit between releases");
            local=index;
        }
        TransferPlan Plan(uint build,TransferPlan game,TransferPlan map,ulong baseGid,ulong dlcGid)
        {
            var depots=game.Depots.Select(d=>d.Pack.Dlc==0?d with{Gid=baseGid}:
                map.Depots.Single(y=>y.Pack==d.Pack) with{Gid=dlcGid}).ToArray();
            var files=game.Files.Where(f=>f.Depot==AsaInstall.Base).Concat(map.Files.Where(f=>f.Depot!=AsaInstall.Base)).ToArray();
            return game with{Build=build,Depots=depots,Files=files};
        }
        void Apply(TransferPlan next,int changes,bool retry=false,bool abort=false)
        {
            var manifest=AsaInstall.Read(lib)!;
            var news=new ReleaseInfo(next.Build,next.Depots,AsaInstall.Id);
            Assert(PatchIndex.Available(news,manifest),"offered eligible build");
            var plan=PatchSet.Compare(local,next,p=>PatchSet.OnDisk(lib,p),Storage.Cluster(lib.Root));
            Assert(plan.Changes.Length==changes,"correct subset for next update "+next.Build);
            string current=PatchLedger.Digest(lib.Acf);
            PatchTransaction.Preflight(lib,plan,default);
            int fetch=x.Fetched,check=0;
            using(var journal=PatchLedger.Begin(lib,plan,current)){
                var tx=new PatchTransaction(journal,job,()=>{});
                void Recheck()
                {
                    check++;
                    if(retry||abort)throw new IOException("new release during patch");
                }
                if(retry||abort){
                    Rejected(()=>tx.Forward(next,Case27.Owner,x.Fetch,Recheck),"withhold publication if release changed");
                    Assert(PatchLedger.Digest(lib.Acf)==current,"metadata still original");
                }else tx.Forward(next,Case27.Owner,x.Fetch,Recheck);
            }
            Assert(check==1,"exactly one release recheck");
            if(retry||abort){
                int staged=x.Fetched;
                Assert(PatchLedger.NextStep(lib)==RecoveryStep.Choose,"return to update prompt");
                using var ledger=PatchLedger.Open(lib);
                var tx=new PatchTransaction(ledger,job,()=>{});
                if(abort)tx.Undo();
                else tx.Forward(next,Case27.Owner,x.Fetch,()=>{});
                Assert(x.Fetched==staged,"no duplicate network after release check retry or undo");
            }
            if(changes==0)Assert(x.Fetched==fetch&&plan.Network==0,"no download for metadata-only release");
            if(abort){
                Assert(current==PatchLedger.Digest(lib.Acf),"ACF byte-identical after offline undo");
                Verified(local);
                return;
            }
            Verified(next);
            releases++;
        }
        Verified(a);
        Apply(b,5);
        var mapOnly=Plan(102,b,a,102,803);
        Apply(mapOnly,1,abort:true);
        Apply(mapOnly,1,retry:true);
        Apply(Plan(103,a,a,804,803),4);
        Apply(Plan(104,b,b,805,806),5,abort:true);
        Apply(Plan(104,b,b,805,806),5,retry:true);
        Apply(Plan(105,b,b,807,806),0);
        Apply(Plan(105,b,a,807,808),1);
        Assert(!PatchIndex.Available(new(b.Build,b.Depots,AsaInstall.Id),AsaInstall.Read(lib)!),"no older public build offered");
        Console.WriteLine($"PASS {releases} successive releases, two offline undos, fresh audit after every change");
    }
}
