using ArkLite;
using System.IO;
using System.Security.Cryptography;
using System.Text;
internal static partial class Program
{
    static void Copies25(string fixture)
    {
        string root=Path.Combine(fixture,"snapshots",new string('d',120));
        string where=Recovery.Store(root);
        using var job=new Job(_=>{});
        var rule=new AutoPolicy(3,5);
        Assert(rule.Valid&&rule.Bytes==5000000000&&!new AutoPolicy(0,10).Valid&&!new AutoPolicy(5,-1).Valid,"supported limits only");
        ArchiveInfo Create(string name="TheIsland_02",bool auto=true){
            string saved=Directory.CreateDirectory(Path.Combine(GameSettings.Saved(root),name)).FullName;
            File.WriteAllText(Path.Combine(saved,"TheIsland.ark"),Guid.NewGuid().ToString());
            return Recovery.Create(root,name,where,job,0,auto?rule.Bytes:null);
        }
        var manual=Create(auto:false);
        var other=Create("Other_01");
        var copies=Enumerable.Range(0,5).Select(_=>Create()).ToArray();
        var now=copies[^1];
        Assert(now.Path.Length>260,"long Windows path coverage");
        var all=Recovery.Archives(where);
        Assert(all.Length==7&&all.Count(a=>a.Managed)==6&&!manual.Managed,"identify only tagged automatic copies");
        Assert(AutoCopies.Excess(where,now,all,3,rule.Bytes).Length==2,"count limit");
        Assert(AutoCopies.Excess(where,now,all,10,now.Size+copies[3].Size).Length==3,"byte limit includes newest");
        Assert(AutoCopies.Excess(where,now,all,3,now.Size-1).Length==0,"oversized newest cannot prune");
        Assert(AutoCopies.Excess(where,manual,all,1,rule.Bytes).Length==0,"manual copy cannot expire anything");
        Assert(AutoCopies.Excess(where,now with{Path=Path.Combine(fixture,Path.GetFileName(now.Path))},all,1,rule.Bytes).Length==0,"same directory only");
        using(var cancelled=new Job(_=>{})){
            cancelled.Cancel();
            try{AutoCopies.Prune(where,now,rule,cancelled.Token);throw new Exception("ignored cancellation");}catch(OperationCanceledException){}
        }
        Assert(copies.All(a=>File.Exists(a.Path)),"cancel keeps copies");
        Rejected(()=>Recovery.Create(root,now.Folder,where,job,0,1),"too large backup");
        Assert(!Directory.EnumerateFiles(where,"*.partial").Any()&&Recovery.Archives(where).Length==7,"failed copy leaves no partial and does not rotate");
        Assert(AutoCopies.Prune(where,now,rule,job.Token),"verified rotation");
        Assert(!File.Exists(copies[0].Path)&&!File.Exists(copies[1].Path)&&copies.Skip(2).All(c=>File.Exists(c.Path)),"retain latest three");
        Assert(File.Exists(manual.Path)&&File.Exists(other.Path)&&Recovery.Archives(where).Length==5,"manual and other world kept");
        var newer=Create();
        var original=File.ReadAllBytes(copies[2].Path);
        var changed=original.ToArray();changed[53]^=1;
        File.WriteAllBytes(copies[2].Path,changed);
        Assert(!AutoCopies.Prune(where,newer,rule,job.Token)&&File.Exists(copies[2].Path),"changed automatic archive never deleted");
        File.WriteAllBytes(copies[2].Path,original);
        var latestBytes=File.ReadAllBytes(newer.Path);latestBytes[52]^=1;File.WriteAllBytes(newer.Path,latestBytes);
        Assert(!AutoCopies.Prune(where,newer,rule,job.Token)&&File.Exists(copies[2].Path),"newest archive must remain intact");
        string fake=Path.Combine(where,"world-"+manual.Time+"-"+Guid.NewGuid().ToString("N")+"-auto-"+
            Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(manual.Path)))+".zip");
        File.Copy(manual.Path,fake);
        Assert(!Recovery.Archives(where).Single(a=>a.Path==fake).Managed,"manual ZIP with automatic-looking name protected");
        Assert(File.Exists(Path.Combine(GameSettings.Saved(root),now.Folder,"TheIsland.ark")),"world never pruned");
    }

    static void Switch25(string fixture)
    {
        string home=Path.Combine(fixture,"launcher"),stage=Path.Combine(home,".arklite-update-"+Guid.NewGuid().ToString("N"));
        string receipt=Path.Combine(fixture,"preferences","receipt.json");
        VerifiedBundle Make(string folder,string assembly){
            Directory.CreateDirectory(folder);
            List<string> checksums=[];
            foreach(string name in UpdatePackage.Names.Where(n=>n!=VerifiedBundle.Checksums)){
                string path=Path.Combine(folder,name);
                // Read version resources from local assemblies without running them.
                if(name==VerifiedBundle.App)File.Copy(assembly,path);
                else File.WriteAllText(path,folder+"\n"+name);
                checksums.Add(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))+"  "+name);
            }
            File.WriteAllLines(Path.Combine(folder,VerifiedBundle.Checksums),checksums,Encoding.UTF8);
            return VerifiedBundle.Inspect(folder,null,null,default);
        }
        var first=Make(home,typeof(Program).Assembly.Location);
        var next=Make(stage,typeof(Launcher).Assembly.Location);
        Assert(first.Number.CompareTo(next.Number)<0,"version identity from PE");
        File.WriteAllText(Path.Combine(home,"player.txt"),"unrelated file");
        Rejected(()=>AppSwitch.RequireLocation(home,fixture),"game / server nesting forbidden");
        Rejected(()=>VerifiedBundle.Inspect(stage,next.Number,new string('0',64),default),"reject rehashed target");
        try{AppSwitch.Replace(first,next,receipt,new CancellationToken(true));throw new Exception("cancel ignored");}
        catch(OperationCanceledException){}
        Assert(!File.Exists(receipt)&&File.Exists(first.FileAt(VerifiedBundle.App)),"cancel before transaction");
        using(var deny=File.Open(first.FileAt("BUILD.txt"),FileMode.Open,FileAccess.Read,FileShare.Read)){
            Rejected(()=>AppSwitch.Replace(first,next,receipt,default),"locked file during commit");
        }
        first.Check(default);next.Check(default);
        Assert(!File.Exists(receipt)&&!Directory.EnumerateDirectories(home,".arklite-previous-*").Any(),"restore all files on failed switch");
        string blocker=Path.Combine(fixture,"receipt-blocker");
        File.WriteAllText(blocker,"block creating a directory");
        Rejected(()=>AppSwitch.Replace(first,next,Path.Combine(blocker,"receipt.json"),default),"receipt persistence failure");
        first.Check(default);next.Check(default);
        Guid id=Guid.NewGuid();
        var saved=AppSwitch.CopyCurrent(first,next,id,default);
        var fallback=saved.Bundle(home)!;
        Assert(AppSwitch.RecoverySlot(fallback.Folder,out var parsed)&&parsed==id,"worker restricted to rollback folder");
        foreach(var wrong in new[]{home,stage,home+"-x",fallback.Folder+".exe",Path.Combine(home,".arklite-previous-"+Guid.Empty.ToString("N"))})
            Assert(!AppSwitch.RecoverySlot(wrong,out _),"reject arbitrary worker folder");
        using(var held=File.OpenRead(fallback.FileAt(VerifiedBundle.App))){
            AppSwitch.Replace(first,next,receipt,default,saved);
        }
        var current=VerifiedBundle.Inspect(home,next.Number,next.Manifest,default);
        var prior=AppSwitch.ReadPrior(home,receipt)!;
        var old=prior.Bundle(home)!;
        old.Check(default);
        Assert(old.Number==first.Number&&prior.Active==next.Manifest&&prior.Id==id,"rollback exactly original install");
        Assert(File.ReadAllText(Path.Combine(home,"player.txt"))=="unrelated file","additional user files preserved");
        Rejected(()=>AppSwitch.Replace(current,old with{Manifest=new string('0',64)},receipt,default),"unregistered downgrade rejected");
        var before=File.ReadAllBytes(old.FileAt("BUILD.txt"));
        File.AppendAllText(old.FileAt("BUILD.txt"),"edit");
        Rejected(()=>AppSwitch.Replace(current,old,receipt,default),"changed fallback refused");
        current.Check(default);
        File.WriteAllBytes(old.FileAt("BUILD.txt"),before);
        AppSwitch.Replace(current,old,receipt,default);
        first.Check(default);
        Assert(AppSwitch.ReadPrior(home,receipt)?.Active==first.Manifest&&File.ReadAllText(Path.Combine(home,"player.txt"))=="unrelated file","rollback succeeded");
        Assert((prior with{Tag="../app"}).Bundle(home)==null&&(prior with{Id=Guid.Empty}).Bundle(home)==null,"receipt never supplies path or arguments");
    }
}
