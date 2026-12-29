using ArkLite;
using ArkLite.Delta;
using System.IO;
using System.Security.Cryptography;

internal static partial class Program
{
    // Simulate loss of the process at a durable boundary with throttling on.
    // Only the detached library receives the patch or any recovery files.
    static void VerifyLimitedPatch28(string root)
    {
        using var sample=new Case27(root,wide:true);
        using(var stop=new Job(_=>{},50,25))
        using(var ledger=sample.Begin()){
            bool reached=false;
            try{
                new PatchTransaction(ledger,stop,()=>{},(point,_,_)=>{
                    if(point==Point.Ready.ToString()){
                        reached=true;
                        throw new Interrupted27();
                    }
                }).Forward(sample.Set.After,Case27.Owner,sample.Fetch,()=>{});
            }catch(Interrupted27){}
            Assert(reached&&PatchLedger.Pending(sample.Lib),"interrupted write retains recovery information");
        }
        Assert(AsaInstall.Read(sample.Lib)!.PlanLaunch().Step==AsaPlayStep.RecoverPatch,"never launch with a pending patch");
        using(var resume=new Job(_=>{},100,50))
        using(var ledger=PatchLedger.Open(sample.Lib))
            new PatchTransaction(ledger,resume,()=>{}).Forward(sample.Set.After,Case27.Owner,sample.Fetch,()=>{});
        sample.Check(true);
        Console.WriteLine("PASS restart after interrupted limited patch · verified targets, registration and untouched world");
    }

    static void VerifyFollow28(string root)
    {
        using var x=new Case27(root,compressible:true,wide:true);
        using var job=new Job(_=>{});
        var file=Path.Combine(root,"follow.json");
        Directory.CreateDirectory(x.Lib.Work);
        AsaReceipt.Save(x.Lib,x.Set.Before);
        AsaInstall Game()=>AsaInstall.Read(x.Lib)!;
        AsaList Scan()=>AsaFiles.Inspect(AsaCompare.Scan(Game(),root,default),default);
        var choice=FollowPacking.New(Game());
        FollowPacking.Save(file,choice);
        Assert(!choice.Waiting(Game())&&choice.Matches(Game()),"automatic packing starts with the next build");
        var initial=Scan();
        Assert(FollowPacking.Replaced(initial).Files.Length==0,"untouched packages excluded");
        var first=initial with{Files=initial.Files.Where(f=>f.Relative==Case27.Map).ToArray()};
        Assert(AsaFiles.Apply(first,AsaAction.Quick,[x.Lib],job).Changed==1,"one package under launcher management");
        Assert(FollowPacking.Replaced(Scan()).Files.Length==0,"unchanged compressed packages excluded");

        var exe=x.FileName(AsaCatalog.Exe);
        var saved=x.FileName(Case27.Guard);
        string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
        var originalExe=Hash(exe);
        foreach(var f in x.Set.After.Files.Where(f=>f.Name is Case27.Map or Case27.Pack)){
            var path=x.FileName(f.Name);
            using(var output=File.Create(path+".next"))
                foreach(var part in f.Chunks)output.Write(x.Data[Convert.ToHexString(part.ChunkID!)]);
            File.Move(path+".next",path,true);
        }
        File.WriteAllText(x.Lib.Acf,Handover.Metadata(x.Set.After,Case27.Owner+1));
        Assert(!choice.Matches(Game()),"do not inherit another owner's consent");
        File.WriteAllText(x.Lib.Acf,Handover.Metadata(x.Set.After,Case27.Owner));
        AsaReceipt.Save(x.Lib,x.Set.After);
        var current=Game();
        Assert(choice.Waiting(current)&&choice.Matches(current),"installed update in the same library");
        var list=FollowPacking.Replaced(Scan());
        Assert(list.Files.Single().Relative==Case27.Map,"do not pack untouched files or unrelated new packages");
        var map=x.FileName(Case27.Map);
        string before=Hash(map);
        var hold=choice with{Paused=true};
        FollowPacking.Save(file,hold);
        Assert(FollowPacking.Read(file) is {Paused:true} paused&&!paused.Waiting(Game()),"no re-entry after a power cut");
        int calls=0;
        Rejected(()=>AsaFiles.Apply(list,AsaAction.Quick,[x.Lib],job,()=>{
            if(++calls==3)throw new IOException("simulated Steam restart");
        }),"check again after reading and before writing");
        Assert(calls==3&&Storage.Mode(map)==null&&Hash(map)==before,"interrupted attempt left bytes and mode alone");
        var result=AsaFiles.Apply(list,AsaAction.Quick,[x.Lib],job,()=>{
            if(FollowPacking.Read(file)!=hold)throw new IOException("invalid receipt");
        });
        Assert(result.Changed==1&&result.Saved>0&&Storage.Mode(map)!=null&&Hash(map)==before,"repack preserves game data");
        Assert(FollowPacking.Replaced(Scan()).Files.Length==0&&Storage.Mode(x.FileName(Case27.Pack))==null,"no duplicate or unsolicited changes");
        Assert(originalExe==Hash(exe)&&File.ReadAllText(saved)=="keep","saves and executable untouched");
        FollowPacking.Save(file,FollowPacking.New(Game()));
        Assert(!FollowPacking.Read(file)!.Waiting(current),"success consumes update");
        FollowPacking.Save(file,null);
        Assert(FollowPacking.Read(file)==null,"disabled across restart");
        File.WriteAllText(file,"{}");
        Rejected(()=>FollowPacking.Read(file),"invalid follow state never opts in");
        Console.WriteLine($"PASS copy-only repack · {result.Saved:N0} bytes saved · identical SHA-256");
    }
}
