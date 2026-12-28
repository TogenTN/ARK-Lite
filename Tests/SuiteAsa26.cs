using ArkLite;
using System.IO;
using System.Security.Cryptography;
using SteamKit2;

internal static partial class Program
{
    static async Task SuiteAsa26(string root)
    {
        string dir=Fixture(root);
        try{
            await SparseChecks26(dir);
            var only=new Library(@"C:\Steam");
            var other=new Library(@"E:\Games");var spare=new Library(@"D:\Library");
            Assert(SteamFiles.InstallOrder([only],_=>100).Single()==only,"one-drive install");
            Assert(SteamFiles.InstallOrder([only,other,spare],l=>l==only?100:l==other?3:7).SequenceEqual([spare,other,only]),"secondary drives first with all libraries available");
            Assert(SteamFiles.InstallOrder([], _=>0).Length==0,"no inferred library");
            bool Blocked(Action work){
                try{work();}catch(Exception e)when(e is IOException or InvalidDataException or InvalidOperationException){return true;}
                return false;
            }
            var dirA=new Library(dir,AsaInstall.Id);var dirE=new Library(dir);
            Directory.CreateDirectory(dirA.Apps);
            Assert(dirA.Game!=dirE.Game&&dirA.Work!=dirE.Work&&dirA.Acf!=dirE.Acf,"separate game roots");
            Assert(AsaInstall.Find([dirE])==null,"no ASA from Evolved or stray directory");
            Assert(AsaWrite.Small(@"ShooterGame\Content\Paks\pakchunk0-Windows.pak",1000000),"eligible package");
            Assert(AsaWrite.Large(@"ShooterGame\Content\Paks\pakchunk0-Windows.ucas",202_843_583_712),"streamed package");
            foreach(var p in new[]{@"ShooterGame\Content\Paks\..\pakchunk1-Windows.ucas",@"ShooterGame\Saved\pakchunk1-Windows.ucas",
                @"ShooterGame\Content\Paks\mods\pakchunk1-Windows.ucas",@"ShooterGame\Content\Paks\GLOBAL.EXE",
                @"ShooterGame\Content\Paks\global.bak",@"ShooterGame\Content\Paks\abc.utoc",@"ShooterGame\Content\Paks\global.pak:other"})
                Assert(!AsaWrite.Asset(p,66000),"no unrelated files");
            var take=AsaCatalog.Pick([AsaInstall.Base,3675020]);take.Validate();
            Assert(Blocked(()=>AsaCatalog.Pick([346111]).Validate())&&Blocked(()=>(take with{Branch=Branch.PreAquatica}).Validate())
                &&Blocked(()=>(take with{Mode=PackMode.Max}).Validate()),"no mixed game profiles");
            Assert(Blocked(()=>AsaCatalog.Pick([AsaInstall.Base,AsaInstall.Base]).Validate()),"no duplicates");
            Assert(Blocked(()=>AsaCatalog.Pick([AsaInstall.Base,111]).Validate()),"no unrelated depots");
            var data=new List<Payload>();
            var blocks=new Dictionary<string,byte[]>();
            var random=new Random(391);
            byte[] Add(string name,int len,uint dep=AsaInstall.Base)
            {
                byte[] bytes=new byte[len];
                var parts=new List<DepotManifest.ChunkData>();
                for(int n=0;n<len;){
                    int size=Math.Min(512<<10,len-n);
                    random.NextBytes(bytes.AsSpan(n,size/5));
                    var chunk=bytes[n..(n+size)];
                    byte[] hash=SHA1.HashData(chunk);
                    blocks[Convert.ToHexString(hash)]=chunk;
                    parts.Add(new(hash,0,(ulong)n,(uint)size,(uint)size));
                    n+=size;
                }
                data.Add(new(dep,name,len,SHA1.HashData(bytes),parts.ToArray()));
                return bytes;
            }
            string pkg=@"ShooterGame\Content\Paks\pakchunk0-Windows.pak";
            byte[] oldPayload=Add(pkg,(34<<20)+669);
            Add(@"ShooterGame\Content\Paks\pakchunk7-Windows.utoc",33<<20,3675020);
            Add(AsaCatalog.Exe,63300);
            Add(@"ShooterGame\Content\Paks\unknown.pak",600000);
            Add(@"ShooterGame\Content\Paks\global.ucas",205000);
            var plan=new TransferPlan(take,87,take.Items.Select((item,i)=>
                new Published(item,(ulong)(i+9),data.Where(f=>f.Depot==item.Depot).Sum(f=>f.Length),2000,"public")).ToArray(),
                data.ToArray(),[AsaInstall.Packages]);
            Assert(plan.Key.StartsWith("ASA2399830|")&&plan.Expect==plan.Logical,"ASA-specific conservative plan");
            Assert(Blocked(()=>TransferRecord.Begin(dirE,plan)),"cannot direct an ASA transfer into the ASE library");
            var policy=new Safety(24L<<20,3);
            int requests=0;
            Task<int> Fetch(uint depot,DepotManifest.ChunkData part,byte[] bytes,CancellationToken ct)
            {
                Interlocked.Increment(ref requests);
                var chunk=blocks[Convert.ToHexString(part.ChunkID!)];
                chunk.CopyTo(bytes,0);
                return Task.FromResult(chunk.Length);
            }
            using(var bad=new Job(_=>{})){
                Task<int> BadBlock(uint depot,DepotManifest.ChunkData part,byte[] bytes,CancellationToken ct){
                    var result=Fetch(depot,part,bytes,ct);bytes[0]^=83;return result;
                }
                try{await new Transfer(dirA,plan,bad,policy,BadBlock).RunAsync();throw new Exception("accepted a bad chunk");}
                catch(InvalidDataException){Assert(!File.Exists(dirA.Acf)&&!Directory.Exists(dirA.Game),"no unverified handover");}
            }
            requests=0;
            using(var stopped=new Job(_=>{})){
                async Task<int> Stop(uint depot,DepotManifest.ChunkData block,byte[] bytes,CancellationToken ct){
                    var result=await Fetch(depot,block,bytes,ct);
                    if(requests>13)stopped.Cancel();
                    return result;
                }
                try{await new Transfer(dirA,plan,stopped,policy,Stop).RunAsync();throw new Exception("not canceled");}
                catch(OperationCanceledException){Assert(TransferRecord.Existing(dirA)?.Key==plan.Key,"stored resume state");}
            }
            Assert(Blocked(()=>TransferRecord.Begin(dirA,plan with{Build=99})),"don't mix Steam builds");
            requests=0;
            using var job=new Job(_=>{});
            var result=await new Transfer(dirA,plan,job,policy,Fetch).RunAsync();
            Assert(requests<data.Sum(p=>p.Chunks.Length),"verified partial chunks reused");
            Assert(result.Outcome.Saved>0&&result.Receipts.Count==data.Count,"complete receipts");
            Assert(Directory.GetFiles(dirA.Parts).Length==0&&File.Exists(Path.Combine(dirA.Stage,AsaCatalog.Exe)),"all files finalized");
            Assert(Storage.Mode(Path.Combine(dirA.Stage,pkg))==PackMode.Fast,"WOF packed while downloading");
            Assert(Storage.Mode(Path.Combine(dirA.Stage,AsaCatalog.Exe))==null&&Storage.Mode(Path.Combine(dirA.Stage,@"ShooterGame\Content\Paks\unknown.pak"))==null,"skip binaries and unrelated files");
            var resume=await new Transfer(dirA,plan,job,policy,(_,_,_,_)=>throw new Exception("unexpected re-download")).RunAsync();
            Assert(result.Outcome.Saved==resume.Outcome.Saved,"no duplicate compression");
            Assert(Blocked(()=>Handover.Publish(dirA,plan,1,new(),job,()=>{})),"reject missing receipts");
            Assert(Blocked(()=>Handover.Publish(dirA,plan,1,resume.Receipts,job,()=>throw new IOException())),"guard Steam state");
            Handover.Publish(dirA,plan,1,resume.Receipts,job,()=>{});
            var game=AsaInstall.Read(dirE)!;Assert(game.Ready&&game.Build==87&&game.Size==plan.Logical,"ASA manifest");
            Assert(game.Depots.Length==2&&game.Depots.Single(x=>x.Dlc!=0).Map=="Ragnarok","correct ASA DLC");
            Assert(!File.Exists(dirE.Acf)&&!Directory.Exists(dirE.Work)&&!Directory.Exists(dirE.Game),"ASE unaffected");
            Assert(Blocked(()=>dirA.ReadyForNew()),"installed game never overwritten");
            Assert(AsaReceipt.Read(game).Length==3&&AsaReceipt.Read(game with{Build=88}).Length==0,"version bound receipt");
            var report=AsaCompare.Scan(game,null,job.Token);
            Assert(report.Changed==null&&report.Packages.Length==3&&report.Plan([3675020]).WorkAfter==null,"missing Steam cache fallback");
            var realList=AsaFiles.Inspect(report,job.Token);
            Assert(realList.Files.Length==3&&realList.Select(AsaAction.Quick).Length==0&&realList.Select(AsaAction.Restore).Length==3,"owned compressed set");
            var replacement=oldPayload.ToArray();replacement[101]^=239;
            string tmp=Path.Combine(dir,"patched.bin"),full=Path.Combine(dirA.Game,pkg);
            File.WriteAllBytes(tmp,replacement);
            File.Move(tmp,full,true);
            var replaced=AsaFiles.Inspect(report,job.Token);
            Assert(replaced.Files.Count(f=>f.Replaced)==1&&replaced.Select(AsaAction.Restore).Length==2,"replaced file does not inherit ownership");
            Assert(Blocked(()=>AsaFiles.Apply(replaced,AsaAction.Quick,[dirE],job)),"mismatched manifest blocked");
            Assert(Storage.Mode(full)==null&&replacement.SequenceEqual(File.ReadAllBytes(full)),"failed verification changes nothing");
            var verified=report with{Packages=report.Packages.Select(p=>p.Name==Path.GetFileName(pkg)?p with{Hash=SHA1.HashData(replacement)}:p).ToArray()};
            var patch=AsaFiles.Inspect(verified,job.Token);
            string temp=Path.Combine(dirA.Apps,"downloading","2399830","block.part");
            Directory.CreateDirectory(Path.GetDirectoryName(temp)!);File.WriteAllText(temp,"busy");
            Assert(Blocked(()=>AsaFiles.Apply(patch,AsaAction.Quick,[dirE],job)),"Steam staging blocks compression");
            File.Move(temp,Path.Combine(dir,"stopped.tmp"));
            Assert(AsaFiles.Apply(patch,AsaAction.Quick,[dirE],job).Changed==1,"only the replaced package is repacked");
            Assert(replacement.SequenceEqual(File.ReadAllBytes(full)),"repacked bytes unchanged");
            var finished=AsaFiles.Inspect(verified,job.Token);
            Assert(finished.Select(AsaAction.Quick).Length==0&&finished.Saved>0,"all eligible files packed");
            Assert(AsaFiles.Apply(finished,AsaAction.Restore,[dirE],job).Changed==3,"rollback only owned data");
            Assert(Storage.Mode(full)==null&&replacement.SequenceEqual(File.ReadAllBytes(full)),"restored updated bytes");
            Assert(AsaFiles.Inspect(verified,job.Token).Saved==0,"clear owners on restore");
            var testParts=new[]{new AsaPart(new(AsaInstall.Base,3,220,0),100,2),new AsaPart(new(2827030,7,26,2827030),22,2),
                new AsaPart(new(3675020,8,35,3675020),30,1),new AsaPart(new(3982310,9,45,3982310),28,2)};
            var actual=report with{Parts=testParts};
            Assert(actual.Suggest(50).SetEquals([2827030u,3675020u]),"smallest pair covering goal");
            Assert(actual.Suggest(41).SetEquals([3982310u])&&actual.Suggest(0).Count==0&&actual.Suggest(200).Count==3,"safe suggestion limits");
            Assert(actual.Plan([2827030,AsaInstall.Base,55])==new AsaPreview(26,22,158,1),"only optional depots count");
            Assert(Blocked(()=>(game with{State=6}).CheckIdle([dirE])),"pending update is read-only");
            Assert(Blocked(()=>(game with{Target=111}).CheckIdle([dirE])),"target mismatch rejected");
            using var cancel=new Job(_=>{});cancel.Cancel();
            try{AsaCompare.Scan(game,null,cancel.Token);throw new Exception("ignored cancellation");}
            catch(OperationCanceledException){Assert(true,"cancel before cache scan");}
            Console.WriteLine($"PASS {checks} Ascended and streamed download checks.");
        }finally{EndFixture(root,dir);}
    }
}
