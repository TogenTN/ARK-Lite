using ArkLite;
using ArkLite.Delta;
using System.IO;
using System.Diagnostics;
using System.Security.Cryptography;
using SteamKit2;

internal static partial class Program
{
    sealed class Interrupted27:Exception {}
    static void Worker27(string root,string[] args)
    {
        string dir=Path.Combine(root,"ase-two-"+Guid.ParseExact(args[1],"N").ToString("N"));
        PathRules.CheckNoLinks(dir);
        if(!Directory.Exists(dir)||new DriveInfo(Path.GetPathRoot(dir)!).DriveFormat!="NTFS")throw new IOException();
        using var job=new Job(_=>{});
        var test=new Case27(root,dir);
        if(args[3] is "auto-setup" or "auto-login" or "auto-transfer"){
            CrashWatchWorker27(test,root,args[2],args[3],job);
            throw new Exception("Missed automatic update interruption");
        }
        if(args[3] is "after-move" or "after-recipe"){
            var local=new Library(Path.Combine(dir,"delivery"),AsaInstall.Id);
            if(!Directory.Exists(local.Apps)||File.Exists(local.Acf)||Directory.Exists(local.Game)||PatchLedger.Digest(test.Lib.Acf)!=args[2])
                throw new InvalidDataException();
            var result=new Transfer(local,test.Set.After,job,new(64L<<20,2),test.Fetch).RunAsync().GetAwaiter().GetResult();
            Handover.Publish(local,test.Set.After,Case27.Owner,result.Receipts,job,()=>{
                if(args[3]=="after-recipe"&&AsaDelivery.Pending(local)&&!File.Exists(local.Recipe))Environment.Exit(84);
            },()=>{if(args[3]=="after-move")Environment.Exit(83);});
            throw new Exception("Missed fresh-install interruption");
        }
        if(args[3] is "world" or "server-world"){
            var old=AsaWorlds.Inspect(test.Lib,args[3]=="server-world",default).Copies.Single(c=>c.Id==Guid.ParseExact(args[2],"N"));
            AsaWorlds.Restore(old,job,()=>Environment.Exit(82));
            return;
        }
        using var book=PatchLedger.Open(test.Lib);
        if(PatchIndex.Id(test.Set.Before)!=book.Header.OldIndex||PatchIndex.Id(test.Set.After)!=book.Header.NewIndex||
           book.Header.Session!=Guid.ParseExact(args[2],"N"))throw new InvalidDataException();
        string when=args[3].TrimStart('-');
        var tx=new PatchTransaction(book,job,()=>{},(point,i,s)=>{
            if(point==when)Environment.Exit(81); // No finally, no flush beyond the recorded checkpoint.
        });
        if(args[3].StartsWith('-'))tx.Undo();
        else tx.Forward(test.Set.After,Case27.Owner,test.Fetch,()=>{});
    }
    static void Crash27(string root)
    {
        using var job=new Job(_=>{});
        foreach(var point in new[]{"Writing","Committed","swap","commit-ready","commit-replaced","-Writing","-swap"}){
            using var test=new Case27(root);
            string session;
            using(var journal=test.Begin()){
                session=journal.Header.Session.ToString("N");
                if(point.StartsWith('-')){
                    Rejected(()=>new PatchTransaction(journal,job,()=>{}).Forward(test.Set.After,Case27.Owner,test.Fetch,()=>throw new IOException()),"pre-rollback stop");
                }
            }
            var worker=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Directory.GetCurrentDirectory()};
            worker.ArgumentList.Add("worker27");worker.ArgumentList.Add(Path.GetFileName(test.Lib.Root)[8..]);
            worker.ArgumentList.Add(session);worker.ArgumentList.Add(point);
            using var child=Process.Start(worker)??throw new IOException();
            if(!child.WaitForExit(90000)){child.Kill();child.WaitForExit();throw new TimeoutException();}
            Assert(child.ExitCode==81,"confirmed simulated death "+point);
            bool undo=point.StartsWith('-')||point is "swap" or "Committed";
            using(var reopened=PatchLedger.Open(test.Lib)){
                var tx=new PatchTransaction(reopened,job,()=>{});
                if(!tx.FinalizeReceipts()){
                    if(undo)tx.Undo();
                    else tx.Forward(test.Set.After,Case27.Owner,test.Fetch,()=>{});
                }
            }
            test.Check(!undo);
            Console.WriteLine("PASS child terminated and recovered "+point);
        }
        foreach(bool server in new[]{false,true}){
            using var x=new Case27(root);
            if(server){
                string h=Path.Combine(x.Lib.Apps,"common",AsaServer.Folder,AsaServer.Binary);
                Directory.CreateDirectory(Path.GetDirectoryName(h)!);File.WriteAllText(h,"test");
                File.WriteAllText(Path.Combine(x.Lib.Apps,"appmanifest_2430930.acf"),
                    "\"AppState\" { \"appid\" \"2430930\" \"installdir\" \""+AsaServer.Folder+"\" \"StateFlags\" \"4\" \"buildid\" \"201\" }");
            }
            var area=new AsaArea(x.Lib,server,server?"SavedArks":"SavedArksLocal");
            string leaf=@"TheIsland_WP\world.ark";
            string file=Path.Combine(area.Source,leaf);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);File.WriteAllText(file,"chosen save");
            var chosen=AsaWorlds.Create(area,job);
            File.WriteAllText(file,"current save");
            var worker=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Directory.GetCurrentDirectory()};
            worker.ArgumentList.Add("worker27");worker.ArgumentList.Add(Path.GetFileName(x.Lib.Root)[8..]);
            worker.ArgumentList.Add(chosen.Id.ToString("N"));worker.ArgumentList.Add(server?"server-world":"world");
            using var child=Process.Start(worker)??throw new IOException();
            if(!child.WaitForExit(90000))throw new TimeoutException();
            Assert(child.ExitCode==82&&!Directory.Exists(area.Source),"stopped between two world renames");
            var pending=AsaWorlds.Interrupted(x.Lib,server)??throw new IOException("Missing recovery prompt");
            Assert(pending.Area==area&&pending.Selected==chosen.Id,"pending world recognized");
            if(!server)Assert(AsaInstall.Read(x.Lib)!.PlanLaunch()==new AsaLaunch(AsaPlayStep.RecoverWorld,pending),"play cannot bypass an unfinished restore");
            if(server)Rejected(()=>AsaServer.Read(x.Lib)!.Preflight(AsaInstall.Read(x.Lib)!,AsaProfile.Initial),"avoid starting empty server world");
            var staged=Path.Combine(pending.Fresh,leaf);
            string previous=Path.Combine(pending.Original.Content,leaf);
            Assert(File.ReadAllText(previous)=="current save"&&File.ReadAllText(staged)=="chosen save","both copies remain");
            var time=File.GetLastWriteTimeUtc(staged);
            File.WriteAllText(staged,"altered sav");File.SetLastWriteTimeUtc(staged,time);
            Rejected(()=>AsaWorlds.Resume(pending,job),"reject changed payload");
            File.WriteAllText(staged,"chosen save");File.SetLastWriteTimeUtc(staged,time);
            Directory.CreateDirectory(area.Source);
            Rejected(()=>AsaWorlds.Resume(pending,job),"never overwrite recreated folder");
            Directory.Delete(area.Source,false);
            AsaWorlds.Resume(pending,job);
            Assert(File.ReadAllText(file)=="chosen save"&&File.ReadAllText(previous)=="current save","both versions after resume");
            Assert(AsaWorlds.Interrupted(x.Lib,server)==null&&!Directory.Exists(pending.Work),"world recovery retired");
            Rejected(()=>AsaWorlds.Resume(pending,job),"replayed request");
            Console.WriteLine("PASS child terminated during world restore. Server "+server);
        }
        Delivery27(root,job);
        CrashWatch27(root,job);
        Console.WriteLine($"PASS {checks} cross-process checks");
    }
    sealed class Case27:IDisposable
    {
        internal const ulong Owner=76561198000001111;
        internal const string Pack=@"ShooterGame\Content\Paks\pakchunk0-Windows.ucas";
        internal const string Map=@"ShooterGame\Content\Paks\pakchunk3-Windows.pak";
        internal const string Guard=@"ShooterGame\Saved\SavedArksLocal\TheIsland_WP\world.ark";
        internal readonly Library Lib;
        internal readonly PatchSet Set;
        internal readonly string Acf;
        readonly string root;
        internal readonly Dictionary<string,byte[]> Data=new();
        internal int Fetched;
        internal string FileName(string name)=>PathRules.FileUnder(Lib.Game,name);
        internal Case27(string root,string? reopen=null,bool compressible=false,bool wide=false)
        {
            this.root=root;
            Lib=new(reopen??Fixture(root),AsaInstall.Id);
            bool create=reopen==null;
            var random=new Random(2427);
            byte[] Chunk(int n){var b=new byte[n];random.NextBytes(b);return b;}
            var pool=Enumerable.Range(0,24).Select(i=>Chunk((wide?700003:64003)+i)).ToArray();
            if(compressible)
                foreach(var blob in pool)Array.Clear(blob,100,blob.Length-100);
            var choices=AsaCatalog.Pick([AsaInstall.Base,2827030]);
            Payload PayloadOf(string name,uint depot,params byte[][] chunks){
                var parts=new List<DepotManifest.ChunkData>();
                using var buf=new MemoryStream();
                foreach(var bytes in chunks){
                    var hash=SHA1.HashData(bytes);Data[Convert.ToHexString(hash)]=bytes;
                    parts.Add(new(hash,0,(ulong)buf.Length,(uint)bytes.Length+10,(uint)bytes.Length));
                    buf.Write(bytes);
                }
                return new(depot,name,buf.Length,SHA1.HashData(buf.ToArray()),parts.ToArray());
            }
            var baseId=AsaInstall.Base;
            var a=PayloadOf(Pack,baseId,pool[..16]);
            var altered=pool[..16].ToArray();
            (altered[5],altered[8])=(altered[8],altered[5]);
            if(wide)Array.Reverse(altered,1,8);
            altered[12]=pool[16];altered[13]=pool[17];
            var b=PayloadOf(Pack,baseId,altered);
            var c=PayloadOf(Map,2827030,pool[..14]);
            var moved=pool[..14].ToArray();moved[7]=pool[19];
            var d=PayloadOf(Map,2827030,moved);
            var same=PayloadOf(@"Engine\Content\Shared.bin",baseId,pool[1]);
            var p=PayloadOf(AsaCatalog.Exe,baseId,pool[0]);
            var q=PayloadOf(AsaCatalog.Exe,baseId,pool[1],pool[2]);
            var remove=PayloadOf(@"ShooterGame\Binaries\Win64\Remove.dll",baseId,pool[14]);
            var add=PayloadOf(@"Engine\Content\New\New.bin",baseId,pool[20],pool[21]);
            TransferPlan Make(uint build,params Payload[] files)=>new(choices,build,choices.Items.Select((item,i)=>
                new Published(item,build+(ulong)i,files.Where(f=>f.Depot==item.Depot).Sum(f=>f.Length),70000,"public")).ToArray(),files,[]);
            var old=Make(100,a,c,same,p,remove);
            var next=Make(102,b,d,same,q,add);
            Set=PatchSet.Compare(old,next,k=>k.Length);
            if(create){
                foreach(var f in old.Files){
                    var path=FileName(f.Name);Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    using var output=File.Create(path);
                    foreach(var part in f.Chunks)output.Write(Data[Convert.ToHexString(part.ChunkID!)]);
                }
                Directory.CreateDirectory(Path.GetDirectoryName(FileName(Guard))!);
                File.WriteAllText(FileName(Guard),"keep");
                File.WriteAllText(Lib.Acf,Handover.Metadata(old,Owner).Replace("\"LastPlayed\"\t\t\"0\"","\"LastPlayed\"\t\t\"1234\""));
            }
            Acf=PatchLedger.Digest(Lib.Acf);
        }
        internal Task<int> Fetch(uint dep,DepotManifest.ChunkData part,byte[] buffer,CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var bytes=Data[Convert.ToHexString(part.ChunkID!)];
            bytes.CopyTo(buffer,0);Interlocked.Increment(ref Fetched);
            return Task.FromResult(bytes.Length);
        }
        internal PatchLedger Begin(){
            PatchTransaction.Preflight(Lib,Set,default);
            return PatchLedger.Begin(Lib,Set,Acf);
        }
        internal void Check(bool next){
            var plan=next?Set.After:Set.Before;
            Assert(!PatchLedger.Pending(Lib),"clean recovery area");
            Assert(next||Acf==PatchLedger.Digest(Lib.Acf),"old Steam metadata unchanged");
            var game=AsaInstall.Read(Lib);
            Assert(game!=null&&game.Ready&&PatchIndex.Matches(plan,game),"correct Steam version");
            Assert(SteamFiles.ReadKv(Lib.Acf)["LastPlayed"].AsLong()==1234,"keep unknown/user fields");
            Assert(File.ReadAllText(FileName(Guard))=="keep","world unaffected");
            foreach(var f in plan.Files)PatchTransaction.Verify(FileName(f.Name),f,null,default);
            Assert((next?Set.Before:Set.After).Files.ExceptBy(plan.Files.Select(x=>x.Name),x=>x.Name).All(f=>!File.Exists(FileName(f.Name))),"correct deleted files");
            Assert(!File.Exists(Lib.For(Catalog.App).Acf)&&!Directory.Exists(Lib.For(Catalog.App).Game),"no ASE side effects");
            if(next)Assert(PatchIndex.Matches(PatchIndex.Installed(root,game!,default),game!),"full local receipt");
        }
        public void Dispose()=>EndFixture(root,Lib.Root);
    }
    static void Patch27(string root)
    {
        using var job=new Job(_=>{});
        int runs=0;
        foreach(var stop in new[]{"none","staged","armed","Filling","Ready","Writing","Flushed","Committed","Verified",
             "written","advanced","swap","verified","commit-ready","commit-replaced","published"}){
            foreach(bool back in new[]{false,true}){
                if(stop=="none"&&back)continue;
                using var x=new Case27(root);
                Assert(x.Set.Changes.Length==5&&x.Set.Changes.Count(e=>e.Delta!=null)==2,"mixed update paths");
                void Halt(string stage,int i,int step){if(stage==stop)throw new Interrupted27();}
                using(var journal=x.Begin()){
                    var t=new PatchTransaction(journal,job,()=>{},Halt);
                    try{t.Forward(x.Set.After,Case27.Owner,x.Fetch,()=>{});Assert(stop=="none","missed interruption "+stop);}
                    catch(Interrupted27){Assert(stop!="none","unexpected interruption");}
                }
                bool committed=stop is "commit-replaced" or "published";
                if(stop!="none"){
                    Assert(PatchLedger.Pending(x.Lib),"persist checkpoint "+stop);
                    using var reopened=PatchLedger.Open(x.Lib);
                    var tx=new PatchTransaction(reopened,job,()=>{});
                    if(committed)Assert(tx.FinalizeReceipts(),"finish interrupted publication");
                    else if(!back)tx.Forward(x.Set.After,Case27.Owner,x.Fetch,()=>{});
                    else tx.Undo();
                }
                x.Check(!back||committed);
                if(!back)Assert(x.Fetched==7,"no duplicate network blocks "+stop+" fetched "+x.Fetched);
                runs++;
            }
            Console.WriteLine("OK "+stop);
        }
        using(var x=new Case27(root)){
            using(var journal=x.Begin()){
                int request=0;
                Task<int> Lose(uint dep,DepotManifest.ChunkData part,byte[] buf,CancellationToken ct)=>
                    ++request==2?throw new IOException("network"):x.Fetch(dep,part,buf,ct);
                Rejected(()=>new PatchTransaction(journal,job,()=>{}).Forward(x.Set.After,Case27.Owner,Lose,()=>{},1),"stop after a single block");
            }
            using(var journal=PatchLedger.Open(x.Lib))
                new PatchTransaction(journal,job,()=>{}).Forward(x.Set.After,Case27.Owner,x.Fetch,()=>{});
            Assert(x.Fetched==7,"resume within a file");x.Check(true);
        }
        using(var x=new Case27(root)){
            using(var journal=x.Begin()){
                var tx=new PatchTransaction(journal,job,()=>{});
                Rejected(()=>tx.Forward(x.Set.After,42,x.Fetch,()=>{}),"wrong account");
                Rejected(()=>tx.Forward(x.Set.After with{Build=103},Case27.Owner,x.Fetch,()=>{}),"changed build");
                Rejected(()=>tx.Forward(x.Set.After,Case27.Owner,(_,_,bytes,_)=>Task.FromResult(3),()=>{}),"wrong chunk");
                Rejected(()=>PatchLedger.Open(x.Lib),"concurrent launch");
                tx.Undo();
            }
            x.Check(false);
        }
        foreach(var stop in new[]{"swap","Writing","reverted"}){
            using var x=new Case27(root);
            using(var journal=x.Begin()){
                Rejected(()=>new PatchTransaction(journal,job,()=>{}).Forward(x.Set.After,Case27.Owner,x.Fetch,()=>throw new IOException("build changed")),"publication guard");
                try{new PatchTransaction(journal,job,()=>{},(point,i,s)=>{if(point==stop)throw new Interrupted27();}).Undo();throw new Exception("missed reverse stop");}
                catch(Interrupted27){}
            }
            using(var reopened=PatchLedger.Open(x.Lib))new PatchTransaction(reopened,job,()=>{}).Undo();
            x.Check(false);
        }
        Sequence27(root);
        Console.WriteLine($"PASS patch transaction. {runs} forward/reverse interruption paths, {checks} checks");
    }
}
