using ArkLite;
using ArkLite.Delta;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

internal static partial class Program
{
    [DllImport("kernel32.dll",EntryPoint="CreateHardLinkW",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool AddLink27(string link,string file,IntPtr security);
    static void Safety27(string root)
    {
        using var job=new Job(_=>{});
        // Exercise the exact boundary without filling up the developer's disk.
        using(var x=new Case27(root,wide:true)){
            using(var book=x.Begin()){
                var edit=book.Plan.Changes[0];
                var plan=edit.Delta??throw new Exception("expected a windowed first edit");
                var proof=book.Proof(0,true);
                var data=book.Store(edit,proof);
                var engine=new Engine(plan,data);
                long budget=checked(plan.Extra+edit.Expansion+Engine.Reserve+(4L<<20));
                Assert(budget<=book.Plan.Recommended&&Engine.Reserve==Storage.Reserve,"the quote includes the staging reserve");
                void Fill(FileStream dest,long prior)=>PatchChunks.Fill(dest,prior,edit,x.Fetch,job,1,(_,_)=>{});
                Rejected(()=>engine.Stage(Fill,freeForTest:budget-1),"one byte below the staging floor");
                Assert(x.Fetched==0&&new FileInfo(book.Slot(0,".data")).Length==0&&new FileInfo(book.Slot(0,".log")).Length==0,
                    "low space blocks the network and keeps the staging files empty");
                engine.Stage(Fill,freeForTest:budget);
                int count=x.Fetched;
                Assert(count>0,"the exact staging floor permits work");
                long remaining=budget-Math.Min(Storage.Allocated(book.Slot(0,".data")),plan.Permanent);
                Rejected(()=>engine.Stage(Fill,freeForTest:remaining-1),"one byte below the restart floor");
                engine.Stage(Fill,freeForTest:remaining);
                Assert(x.Fetched==count,"resuming uses allocated space and reuses valid downloads");
                PatchTransaction.Verify(book.Target(edit),edit.Old!,proof.Original,default);
                new PatchTransaction(book,job,()=>{}).Undo();
            }
            x.Check(false);
            Console.WriteLine("PASS simulated free-space boundaries on first run and restart");
        }
        using(var x=new Case27(root,compressible:true)){
            var file=x.Set.Before.Files.Single(f=>f.Name==Case27.Map);
            var report=new AsaReport(AsaInstall.Read(x.Lib)!,[],[new(Path.GetFileName(file.Name),file.Length,file.Digest,file.Depot)]);
            var before=AsaFiles.Inspect(report,default);
            var result=AsaFiles.Apply(before,AsaAction.Quick,[x.Lib],job);
            var after=AsaFiles.Inspect(report,default);
            long delta=before.Files.Sum(i=>i.Disk)-after.Files.Sum(i=>i.Disk);
            Assert(result.Saved>0&&delta==result.Saved&&delta==after.Saved,
                $"non-aligned package on disk {delta}, compression {result.Saved}, display {after.Saved}");
            var done=AsaFiles.Apply(after,AsaAction.Restore,[x.Lib],job);
            Assert(done.Saved==-delta&&AsaFiles.Inspect(report,default).Saved==0,"restore physical usage");
        }
        foreach(var cut in new[]{"commit-replaced","published"}){
            using var x=new Case27(root);
            using(var book=x.Begin()){
                var tx=new PatchTransaction(book,job,()=>{},(p,_,_)=>{if(p==cut)throw new Interrupted27();});
                try{tx.Forward(x.Set.After,Case27.Owner,x.Fetch,()=>{});throw new Exception("postcommit stop missed");}
                catch(Interrupted27){}
            }
            Assert(PatchLedger.NextStep(x.Lib)==RecoveryStep.CheckUpdate,"offer verification after publication");
            string raw=File.ReadAllText(x.Lib.Acf);
            string timing=System.Text.RegularExpressions.Regex.Replace(raw,"(\"ScheduledAutoUpdate\"\\s+\")0(\")","$"+"{1}5423$2");
            Assert(raw!=timing,"postcommit schedule fixture");
            foreach(var unsafeRecord in new[]{timing.Replace(Case27.Owner.ToString(),"321"),timing.Replace("english","ukrainian")}){
                Assert(timing!=unsafeRecord,"altered final record");
                File.WriteAllText(x.Lib.Acf,unsafeRecord);
                using var open=PatchLedger.Open(x.Lib);
                Rejected(()=>new PatchTransaction(open,job,()=>{}).Undo(),"foreign completed installation");
                Assert(PatchLedger.Pending(x.Lib)&&File.ReadAllText(x.Lib.Acf)==unsafeRecord,"unrelated record stays unchanged");
            }
            File.WriteAllText(x.Lib.Acf,timing);
            Assert(PatchLedger.NextStep(x.Lib)==RecoveryStep.CheckUpdate,"check published build after Steam rescheduling");
            string stable=x.FileName(@"Engine\Content\Shared.bin");
            var saved=File.ReadAllBytes(stable);
            File.WriteAllBytes(stable,new byte[saved.Length]);
            using(var open=PatchLedger.Open(x.Lib))
                Rejected(()=>new PatchTransaction(open,job,()=>{}).FinalizeReceipts(),"corruption after Steam record was installed");
            Assert(PatchLedger.Pending(x.Lib),"damaged target keeps rollback data");
            File.WriteAllBytes(stable,saved);
            using(var open=PatchLedger.Open(x.Lib))
                Assert(new PatchTransaction(open,job,()=>{}).FinalizeReceipts(),"recovered verified target after scheduling");
            Assert(File.ReadAllText(x.Lib.Acf)==timing,"keep Steam schedule after recovery");
            x.Check(true);
        }
        // Two separate runs with live anchors in between. Stop at the 4 MiB
        // boundary inside the first run, reopen, and verify both directions.
        foreach(bool resume in new[]{false,true}){
            using var x=new Case27(root,wide:true);
            var edit=x.Set.Changes.Single(c=>c.Name==Case27.Pack);
            Assert(edit.Delta!=null&&edit.Delta.Keep.Count>=4,"wide anchored window");
            using(var book=x.Begin()){
                var tx=new PatchTransaction(book,job,()=>{},(p,_,_)=>{
                    if(p=="Writing"&&book.Plan.Changes[book.Position.Index].Name==Case27.Pack)throw new Interrupted27();
                });
                try{tx.Forward(x.Set.After,Case27.Owner,x.Fetch,()=>{});throw new Exception("wide stop missed");}
                catch(Interrupted27){}
            }
            var data=File.ReadAllBytes(x.FileName(Case27.Pack));
            foreach(var part in edit.Old!.Chunks.Where(p=>edit.Delta!.Keep.Contains((long)p.Offset)))
                Assert(data.AsSpan((int)part.Offset,(int)part.UncompressedLength).SequenceEqual(x.Data[Convert.ToHexString(part.ChunkID!)]),"anchor survived interruption");
            using(var book=PatchLedger.Open(x.Lib)){
                var tx=new PatchTransaction(book,job,()=>{});
                if(resume)tx.Forward(x.Set.After,Case27.Owner,x.Fetch,()=>{});else tx.Undo();
            }
            x.Check(resume);
        }
        using(var x=new Case27(root)){
            using(var book=x.Begin()){
                var tx=new PatchTransaction(book,job,()=>{},(p,_,_)=>{if(p=="Writing")throw new Interrupted27();});
                try{tx.Forward(x.Set.After,Case27.Owner,x.Fetch,()=>{});throw new Exception("stop missed");}
                catch(Interrupted27){}
            }
            var raw=File.ReadAllText(x.Lib.Acf);
            Assert(PatchLedger.NextStep(x.Lib)==RecoveryStep.Choose,"pause allows rollback or resume");
            var timing=raw.Replace("\"ScheduledAutoUpdate\"\t\t\"0\"","\"ScheduledAutoUpdate\"\t\t\"54321\"");
            Assert(raw!=timing,"changed schedule fixture");
            foreach(string unrelated in new[]{
                timing.Replace(Case27.Owner.ToString(),"123"),timing.Replace("english","spanish"),
                timing.Replace("\"buildid\"\t\t\"100\"","\"buildid\"\t\t\"200\""),
                timing.Replace("\"manifest\"\t\t\"100\"","\"manifest\"\t\t\"108\"")}){
                Assert(unrelated!=timing,"changed manifest field");
                File.WriteAllText(x.Lib.Acf,unrelated);
                using var opened=PatchLedger.Open(x.Lib);
                Rejected(()=>new PatchTransaction(opened,job,()=>{}).Undo(),"wrong user, language, build or depot");
            }
            File.WriteAllText(x.Lib.Acf,timing);
            Assert(PatchLedger.NextStep(x.Lib)==RecoveryStep.OnlyUndo,"no QR after precommit Steam scheduling changes");
            using(var opened=PatchLedger.Open(x.Lib)){
                var tx=new PatchTransaction(opened,job,()=>{});
                Rejected(()=>tx.Forward(x.Set.After,Case27.Owner,x.Fetch,()=>{}),"revised metadata blocks forward");
                tx.Undo();
            }
            Assert(File.ReadAllText(x.Lib.Acf)==timing&&!PatchLedger.Pending(x.Lib),"offline undo preserves user's Steam schedule");
            foreach(var f in x.Set.Before.Files)PatchTransaction.Verify(x.FileName(f.Name),f,null,default);
        }
        using(var x=new Case27(root)){
            var before=x.Set.Before;
            var game=AsaInstall.Read(x.Lib)!;
            var newest=x.Set.After;
            var updated=before with{
                Files=before.Files.Select(f=>f.Name==Case27.Map?newest.Files.Single(q=>q.Name==f.Name):f).ToArray(),
                Depots=before.Depots.Select(d=>d.Pack.Dlc!=0?newest.Depots.Single(q=>q.Pack==d.Pack):d).ToArray()};
            ReleaseInfo Info(TransferPlan p)=>new(p.Build,p.Depots,AsaInstall.Id);
            Assert(!PatchIndex.Available(Info(before),game)&&PatchIndex.Matches(Info(before),game),"already current");
            Assert(PatchIndex.Available(Info(newest),game)&&PatchIndex.Available(Info(updated),game),"newer client or map");
            Assert(!PatchIndex.Available(Info(newest with{Build=before.Build}),game),"same-build base mismatch");
            Assert(!PatchIndex.Available(Info(updated with{Build=before.Build-1}),game),"no downgrade");
            Rejected(()=>PatchSet.Compare(before,before,p=>p.Length),"empty release");
            Rejected(()=>PatchSet.Compare(before,newest with{Build=before.Build},p=>p.Length),"base mismatch");
            var plan=PatchSet.Compare(before,updated,p=>p.Length);
            Assert(plan.Changes.Single().Name==Case27.Map,"DLC-only file set");
            var prior=File.GetLastWriteTimeUtc(x.FileName(Case27.Pack));
            PatchTransaction.Preflight(x.Lib,plan,default);
            using(var book=PatchLedger.Begin(x.Lib,plan,x.Acf))
                new PatchTransaction(book,job,()=>{}).Forward(updated,Case27.Owner,x.Fetch,()=>{});
            Assert(PatchIndex.Matches(updated,AsaInstall.Read(x.Lib)!)&&x.Fetched==1&&
                File.GetLastWriteTimeUtc(x.FileName(Case27.Pack))==prior,"map update preserves base and changes manifest ID");
            foreach(var item in updated.Files)PatchTransaction.Verify(x.FileName(item.Name),item,null,default);
        }
        using(var x=new Case27(root)){
            int which=0;
            using(var book=x.Begin()){
                var tx=new PatchTransaction(book,job,()=>{},(p,i,_)=>{if(p=="Writing"){which=i;throw new Interrupted27();}});
                try{tx.Forward(x.Set.After,Case27.Owner,x.Fetch,()=>{});throw new Exception("stop missed");}
                catch(Interrupted27){}
                var change=book.Plan.Changes[which];
                var onlyNew=change.Delta!.Values.Values.First(x=>x.Old==null);
                using var stage=new FileStream(book.Slot(which,".data"),FileMode.Open,FileAccess.ReadWrite,FileShare.None);
                stage.Position=onlyNew.Slot;int b=stage.ReadByte();
                stage.Position=onlyNew.Slot;stage.WriteByte((byte)(b^1));stage.Flush(true);
            }
            using(var book=PatchLedger.Open(x.Lib)){
                var tx=new PatchTransaction(book,job,()=>{});
                Rejected(()=>tx.Forward(x.Set.After,Case27.Owner,x.Fetch,()=>{}),"invalid new-only byte blocks resume");
                tx.Undo();
            }
            x.Check(false);
        }
        using(var x=new Case27(root)){
            var game=AsaInstall.Read(x.Lib)!;
            var plan=x.Set.Before;
            var audit=AsaAudit.Check(game,plan,job);
            Assert(audit.Checked==plan.Files.Length&&audit.Bytes==plan.Logical&&audit.Failed.Length==0,"positive offline file check");
            var path=x.FileName(Case27.Map);
            using(var writer=new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
                byte val=(byte)writer.ReadByte();writer.Position=0;writer.WriteByte((byte)(val^1));
            }
            var corrupt=AsaAudit.Check(game,plan,job);
            Assert(corrupt.Failed.SequenceEqual([Case27.Map])&&File.ReadAllText(x.FileName(Case27.Guard))=="keep","detect damaged file without changes");
            Rejected(()=>AsaAudit.Check(game,x.Set.After,job),"wrong audit list");
            using var stop=new Job(_=>{});stop.Cancel();
            try{AsaAudit.Check(game,plan,stop);throw new Exception("cancel missed");}catch(OperationCanceledException){}
        }
        using(var x=new Case27(root)){
            var next=x.Set.After;
            var previous=x.Set.Before;
            var ready=AsaInstall.Read(x.Lib)!;
            Assert(ready.PlanLaunch() is {Step:AsaPlayStep.Play,SteamUri:"steam://run/2399830"},"ready client dispatches only to the ASA Steam app");
            Assert((ready with{Build=ready.Build+1}).PlanLaunch() is {Step:AsaPlayStep.Refresh,SteamUri:null},"stale client view cannot launch");
            var loading=Path.Combine(x.Lib.Apps,"downloading","2399830");
            Directory.CreateDirectory(loading);
            File.WriteAllText(Path.Combine(loading,"part"),"pending");
            Assert(ready.PlanLaunch() is {Step:AsaPlayStep.Downloads,SteamUri:"steam://open/downloads"},"an active transfer suppresses play");
            File.Move(Path.Combine(loading,"part"),Path.Combine(x.Lib.Root,"paused-test"));
            string announcement=File.ReadAllText(x.Lib.Acf).Replace("\"StateFlags\"\t\t\"4\"","\"StateFlags\"\t\t\"6\"")
                .Replace("\"BytesDownloaded\"\t\t\""+previous.OnWire+"\"","\"BytesDownloaded\"\t\t\"0\"")
                .Replace("\"BytesStaged\"\t\t\""+previous.Logical+"\"","\"BytesStaged\"\t\t\"0\"")
                .Replace("\"TargetBuildID\"\t\t\"100\"","\"TargetBuildID\"\t\t\"102\"");
            File.WriteAllText(x.Lib.Acf,announcement);
            var current=AsaInstall.Read(x.Lib)!;
            Assert(current.State==6&&current.Staged==0&&current.Stage>0&&!current.Ready&&current.CanPlan,"Steam announced pending patch");
            Assert(current.PlanLaunch() is {Step:AsaPlayStep.Updates,SteamUri:null},"all play buttons keep a pending update in the launcher");
            Assert(ready.PlanLaunch().SteamUri==null,"client changed between paint and click");
            PatchCommit.Check(current,Case27.Owner,next.Build);
            File.WriteAllText(x.Lib.Acf,announcement.Replace("\"BytesDownloaded\"\t\t\"0\"","\"BytesDownloaded\"\t\t\"1\""));
            Rejected(()=>PatchCommit.Check(current,Case27.Owner,next.Build),"Steam already received data");
            var partial=AsaInstall.Read(x.Lib)!;
            Assert(!partial.Ready&&!partial.CanPlan&&partial.Mark!=current.Mark,"UI stops offering a second update");
            Assert(partial.PlanLaunch() is {Step:AsaPlayStep.Downloads,SteamUri:"steam://open/downloads"},"an update started in Steam stays in Steam");
            File.WriteAllText(x.Lib.Acf,announcement);
            using(var book=PatchLedger.Begin(x.Lib,x.Set,PatchLedger.Digest(x.Lib.Acf)))
                new PatchTransaction(book,job,()=>{}).Forward(next,Case27.Owner,x.Fetch,()=>{});
            x.Check(true);
        }
        foreach(var stop in new[]{"repacked","retained","unstaged"}){
            foreach(bool restore in new[]{true,false}){
                if(!restore&&stop=="unstaged")continue;
                using var x=new Case27(root,compressible:true);
                var old=x.Set.Before.Files.Single(f=>f.Name==Case27.Map);
                var list=AsaFiles.Inspect(new(AsaInstall.Read(x.Lib)!,[],
                    [new(Path.GetFileName(old.Name),old.Length,old.Digest,old.Depot)]),default);
                AsaFiles.Apply(list,AsaAction.Quick,[x.Lib],job);
                var plan=PatchSet.Compare(x.Set.Before,x.Set.After,p=>PatchSet.OnDisk(x.Lib,p));
                PatchTransaction.Preflight(x.Lib,plan,default);
                using(var book=PatchLedger.Begin(x.Lib,plan,x.Acf)){
                    var tx=new PatchTransaction(book,job,()=>{},(p,_,_)=>{if(p==stop)throw new Interrupted27();});
                    try{
                        if(stop=="unstaged"){
                            Rejected(()=>tx.Forward(plan.After,Case27.Owner,x.Fetch,()=>throw new IOException()),"stop before undo");
                            tx.Undo();
                        }else tx.Forward(plan.After,Case27.Owner,x.Fetch,()=>{});
                        throw new Exception("missing interruption "+stop);
                    }catch(Interrupted27){}
                }
                using(var again=PatchLedger.Open(x.Lib)){
                    var resume=new PatchTransaction(again,job,()=>{});
                    if(restore)resume.Undo();else resume.Forward(plan.After,Case27.Owner,x.Fetch,()=>{});
                }
                x.Check(!restore);
                Assert(Storage.Mode(x.FileName(Case27.Map))==PackMode.Fast,"WOF kept on interruption "+stop);
            }
        }
        using(var x=new Case27(root)){
            var meters=new List<Meter>();
            using var record=new Job(m=>meters.Add(m));
            using var book=x.Begin();
            new PatchTransaction(book,record,()=>{}).Forward(x.Set.After,Case27.Owner,x.Fetch,()=>{});
            Assert(meters.Count>5&&meters.TrueForAll(m=>m.Unit==ProgressUnit.Patch&&m.Files>0&&m.Files<=m.FileTotal&&m.FreeDisk>0),
                "patch file count and free disk without synthetic byte counts");
            Assert(meters.Last().Ratio==1&&meters.Zip(meters.Skip(1)).All(pair=>pair.First.Ratio<=pair.Second.Ratio),
                "overall update progress includes verification without reset");
        }
        foreach(var undo in new[]{true,false}){
            using var x=new Case27(root,compressible:true);
            var path=x.FileName(Case27.Map);
            var game=AsaInstall.Read(x.Lib)!;
            var old=x.Set.Before.Files.Single(f=>f.Name==Case27.Map);
            var newer=x.Set.After.Files.Single(f=>f.Name==Case27.Map);
            AsaList See(Payload content)=>AsaFiles.Inspect(new(AsaInstall.Read(x.Lib)!,[],
                [new(Path.GetFileName(content.Name),content.Length,content.Digest,content.Depot)]),default);
            var result=AsaFiles.Apply(See(old),AsaAction.Quick,[x.Lib],job);
            Assert(result.Changed==1&&result.Saved>0&&Storage.Mode(path)==PackMode.Fast,"real WOF transform");
            Assert(See(old).Select(AsaAction.Restore).Length==1,"recognized previous WOF file");
            var plan=PatchSet.Compare(x.Set.Before,x.Set.After,p=>PatchSet.OnDisk(x.Lib,p));
            var map=plan.Changes.Single(f=>f.Name==Case27.Map);
            Assert(map.Delta==null,"no in-place writes to WOF");
            Assert(map.Local?.Bytes==newer.Length-newer.Chunks[7].UncompressedLength&&
                map.Network==newer.Chunks[7].CompressedLength,"only new map chunks use the network");
            PatchTransaction.Preflight(x.Lib,plan,default);
            using(var book=PatchLedger.Begin(x.Lib,plan,x.Acf)){
                var txn=new PatchTransaction(book,job,()=>{});
                if(undo)Rejected(()=>txn.Forward(plan.After,Case27.Owner,x.Fetch,()=>throw new IOException("rollback")),"stop after WOF replacement");
                else txn.Forward(plan.After,Case27.Owner,x.Fetch,()=>{});
            }
            Assert(x.Fetched==7,"compressed update downloads only missing blocks");
            if(undo){
                using var again=PatchLedger.Open(x.Lib);
                new PatchTransaction(again,job,()=>{}).Undo();
            }
            x.Check(!undo);
            var current=See(undo?old:newer);
            if(undo){
                Assert(Storage.Mode(path)==PackMode.Fast&&current.Select(AsaAction.Restore).Length==1,"old WOF object restored");
            }else{
                Assert(current.Files.Any(f=>f.Relative==Case27.Map&&f.Owned&&f.Saved>0),"new package recompressed and recognized");
            }
            Console.WriteLine("After "+(undo?"rollback":"update")+" WOF = "+(Storage.Mode(path)?.ToString()??"plain"));
        }
        using(var x=new Case27(root)){
            string package=x.FileName(Case27.Pack),other=Path.Combine(x.Lib.Root,"outside.bin");
            Assert(AddLink27(other,package,IntPtr.Zero),"fixture alias");
            try{
                Rejected(()=>PatchTransaction.Preflight(x.Lib,x.Set,default),"hardlink in package");
                Rejected(()=>PatchSet.OnDisk(x.Lib,x.Set.Before.Files.Single(f=>f.Name==Case27.Pack)),"hardlink in quote");
            }finally{File.Delete(other);}
            foreach(var path in new[]{Case27.Guard,@"ShooterGame\Mods\plugin.dll",@"ShooterGame\Binaries\Win64\ShooterGame\Mods\83374\7_8\x.pak",
                @"ShooterGame\Content\Paks\..\Saved\test.ark",@"steamapps\appmanifest.acf",@"x:stream",@"X:\wrong.bin"}){
                Rejected(()=>PatchIndex.ValidName(path),"invalid package destination");
            }
            Rejected(()=>PatchTransaction.Preflight(x.Lib,x.Set with{Peak=x.Lib.Free},default),"insufficient buffer");
            var install=AsaInstall.Read(x.Lib)!;
            Rejected(()=>PatchCommit.Check(install with{State=518},Case27.Owner,x.Set.After.Build),"Steam has started");
            Rejected(()=>PatchCommit.Check(install with{Staged=999},Case27.Owner,x.Set.After.Build),"partly staged");
            Rejected(()=>PatchCommit.Check(install with{Target=202},Case27.Owner,x.Set.After.Build),"newer build");
            x.Check(false);
        }
        using(var x=new Case27(root)){
            using(var book=x.Begin()){
                var tx=new PatchTransaction(book,job,()=>{});
                Rejected(()=>tx.Forward(x.Set.After,Case27.Owner,(_,p,b,_)=>Task.FromResult((int)p.UncompressedLength),()=>{},1),"incorrect full-length download");
                Assert(x.Acf==PatchLedger.Digest(x.Lib.Acf),"no ACF changes after corrupt network");
                foreach(var file in x.Set.Before.Files)PatchTransaction.Verify(x.FileName(file.Name),file,null,default);
                tx.Undo();
            }
            x.Check(false);
        }
        foreach(string part in new[]{"transaction.dat","cursor.dat","previous.bin","next.bin"}){
            using var x=new Case27(root);
            string path;
            using(var book=x.Begin())path=book.PathOf(part);
            var original=File.ReadAllBytes(path);var bad=original.ToArray();bad[bad.Length/2]^=53;
            File.WriteAllBytes(path,bad);
            Rejected(()=>{using var damaged=PatchLedger.Open(x.Lib);},"changed "+part);
            File.WriteAllBytes(path,original);
            using(var recovered=PatchLedger.Open(x.Lib))new PatchTransaction(recovered,job,()=>{}).Undo();
            x.Check(false);
        }
        foreach(bool finish in new[]{false,true}){
            using var x=new Case27(root);
            using(var book=x.Begin()){
                var tx=new PatchTransaction(book,job,()=>{},(p,_,_)=>{if(p=="Writing")throw new Interrupted27();});
                try{tx.Forward(x.Set.After,Case27.Owner,x.Fetch,()=>{});throw new Exception("stop missed");}
                catch(Interrupted27){}
                string log=book.Slot(book.Position.Index,".log");
                var data=File.ReadAllBytes(log);data[0]^=1;File.WriteAllBytes(log,data);
            }
            using(var again=PatchLedger.Open(x.Lib)){
                var tx=new PatchTransaction(again,job,()=>{});
                if(finish)tx.Forward(x.Set.After,Case27.Owner,x.Fetch,()=>{});else tx.Undo();
            }
            x.Check(finish);
        }
        using(var x=new Case27(root)){
            // Verify location as well as content. A byte-identical but unrelated
            // replacement must never be patched or removed under the old receipt.
            string name;
            using(var book=x.Begin()){
                var tx=new PatchTransaction(book,job,()=>{},(p,_,_)=>{if(p=="armed")throw new Interrupted27();});
                try{tx.Forward(x.Set.After,Case27.Owner,x.Fetch,()=>{});throw new Exception("stop missed");}catch(Interrupted27){}
                name=book.Target(book.Plan.Changes[book.Position.Index]);
            }
            File.Move(name,name+".original");
            File.Copy(name+".original",name);
            using(var again=PatchLedger.Open(x.Lib)){
                var tx=new PatchTransaction(again,job,()=>{});
                Rejected(()=>tx.Forward(x.Set.After,Case27.Owner,x.Fetch,()=>{}),"file ID changed");
                Rejected(()=>tx.Undo(),"rollback file ID changed");
            }
            Assert(File.ReadAllBytes(name).SequenceEqual(File.ReadAllBytes(name+".original")),"unrelated replacement unchanged");
            File.Move(name,name+".unrelated");
            File.Move(name+".original",name);
            using(var recovered=PatchLedger.Open(x.Lib))new PatchTransaction(recovered,job,()=>{}).Undo();
            x.Check(false);
        }
        Console.WriteLine("PASS "+checks+" compression and recovery guard checks");
    }
}
