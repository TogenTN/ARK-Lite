using ArkLite;
using ArkLite.Delta;
using SteamKit2;
using System.IO;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

internal static partial class Program
{
    static void Copy27(string root,string client,bool scale,bool packed=false,bool full=false,bool refresh=false,bool automatic=false)
    {
        string dir=Path.GetFullPath(root);
        PathRules.RequireNtfs(dir);
        if(dir.StartsWith(@"C:\",StringComparison.OrdinalIgnoreCase)||dir.Split('\\').Contains("steamapps",StringComparer.OrdinalIgnoreCase)||
           dir.Contains("steamlibrary",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Use a scratch directory outside Steam and C.");
        var clock=Stopwatch.StartNew();
        var (installed,old,latest)=History27(client);
        string acf=PatchLedger.Digest(installed.Lib.Acf);
        string fixture=Fixture(dir);
        var lib=new Library(fixture,AsaInstall.Id);
        var refs=new Dictionary<string,(FileStream Source,long Offset)>();
        var simulated=new Dictionary<string,string>();
        var sources=new Dictionary<string,FileStream>(StringComparer.OrdinalIgnoreCase);
        var before=new List<Payload>();var after=new List<Payload>();
        const ulong owner=123;
        long reused=0,substitute=0,wire=0,download=0;
        int items=0;
        static void StandIn(string key,Span<byte> span){
            Span<byte> seed=stackalloc byte[32];SHA256.HashData(Convert.FromHexString(key),seed);
            seed[..Math.Min(32,span.Length)].CopyTo(span);
            for(int n=32;n<span.Length;n*=2)span[..Math.Min(n,span.Length-n)].CopyTo(span[n..]);
        }
        using var job=new Job(m=>{});
        try{
            if(full){
                PathRules.CheckNoLinks(dir);
                if(scale||packed||installed.Lib.IsTransferring||AsaInstall.Active())throw new IOException("Use an idle, separate test location.");
                if(old.Files.Length!=latest.Files.Length||old.Files.ExceptBy(latest.Files.Select(f=>f.Name),f=>f.Name).Any())
                    throw new InvalidDataException("This historical fixture expects matching paths");
                Storage.RequireSpace(dir,checked(old.Logical+(64L<<30)));
            }else Storage.RequireSpace(dir,scale?4L<<30:30L<<30);
            void Quiet(){
                if(!full&&!automatic)return;
                if(AsaInstall.Active()||installed.Lib.IsTransferring||PatchLedger.Digest(installed.Lib.Acf)!=acf)
                    throw new IOException("Source is busy. Discarding private fixture.");
                Storage.RequireSpace(dir,32L<<30);
            }
            string[] names=["pakchunk0-Windows.pak","pakchunk0-Windows.utoc","pakchunk3-Windows.ucas","pakchunk3-Windows.utoc",
                "pakchunk5-Windows.ucas","pakchunk5-Windows.utoc","pakchunk7-Windows.utoc",
                "pakchunk9-Windows.utoc","global.ucas","global.utoc"];
            if(refresh)names=["pakchunk0-Windows.utoc","pakchunk2-Windows.ucas","pakchunk2-Windows.utoc"];
            if(packed)names=["pakchunk0-Windows.utoc","pakchunk2-Windows.ucas","pakchunk2-Windows.utoc",
                "pakchunk0-Windows.pak","pakchunk6-Windows.ucas"];
            if(!scale&&!full){
                byte[] placeholder=Encoding.UTF8.GetBytes("Non-executable test fixture");
                var exe=new Payload(AsaInstall.Base,AsaCatalog.Exe,placeholder.Length,SHA1.HashData(placeholder),
                    [new(SHA1.HashData(placeholder),0,0,77,(uint)placeholder.Length)]);
                var name=Path.Combine(lib.Game,exe.Name);
                Directory.CreateDirectory(Path.GetDirectoryName(name)!);
                File.WriteAllBytes(name,placeholder);before.Add(exe);after.Add(exe);
            }
            foreach(var target in latest.Files){
                var previous=old.Files.Single(f=>f.Name==target.Name);
                if(Edit.Same(target,previous))continue;
                if(!full&&!scale&&(!names.Contains(Path.GetFileName(target.Name))||!AsaWrite.Asset(target.Name,Math.Max(target.Length,16384))))continue;
                Console.WriteLine($"Preparing separate {(scale?"1:1024":"full-size")} copy {Path.GetFileName(target.Name)}");
                var cached=new Dictionary<string,DepotManifest.ChunkData>(StringComparer.Ordinal);
                if(!scale){
                    string original=PathRules.FileUnder(installed.Root,target.Name);PathRules.CheckNoLinks(original);
                    if(AsaInstall.Active()||installed.Lib.IsTransferring||PatchLedger.Digest(installed.Lib.Acf)!=acf)throw new IOException("Steam is busy");
                    var input=new FileStream(original,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,1,FileOptions.RandomAccess);
                    sources.Add(target.Name,input);
                    Storage.EnsureLocation(input.SafeFileHandle,original);
                    Assert(input.Length==target.Length,"original length");
                    foreach(var c in target.Chunks){
                        string id=Convert.ToHexString(c.ChunkID!);cached[id]=c;refs[id]=(input,(long)c.Offset);
                    }
                }
                var path=PathRules.FileUnder(lib.Game,previous.Name);Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var buffer=new byte[2<<20];
                Payload Simulate(Payload payload,bool baseline){
                    if(!scale&&!baseline)return payload;
                    var parts=new List<DepotManifest.ChunkData>(payload.Chunks.Length);
                    using var digest=IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
                    using var output=baseline?new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,1<<20):null;
                    if(packed&&output!=null&&AsaWrite.Large(payload.Name,payload.Length))
                        Assert(SetSparse26(output.SafeFileHandle,0x900C4,IntPtr.Zero,0,IntPtr.Zero,0,out _,IntPtr.Zero),"sparse copy");
                    long cursor=0,showAt=8L<<30;
                    foreach(var chunk in payload.Chunks){
                        string key=Convert.ToHexString(chunk.ChunkID!);
                        int size=checked((int)chunk.UncompressedLength);
                        if(scale)size=Math.Max(32,(size+1023)/1024);
                        if(buffer.Length<size)buffer=new byte[size];
                        var span=buffer.AsSpan(0,size);
                        if(!scale&&cached.TryGetValue(key,out var live)){
                            Bytes.Read(sources[target.Name],(long)live.Offset,span);
                            reused+=size;
                        }else{StandIn(key,span);substitute+=size;}
                        byte[] sha=SHA1.HashData(span);
                        if(!scale&&cached.ContainsKey(key)&&!sha.AsSpan().SequenceEqual(chunk.ChunkID!))throw new InvalidDataException("Changed source");
                        if(!baseline)simulated.TryAdd(Convert.ToHexString(sha),key);
                        parts.Add(new(sha,0,(ulong)cursor,(uint)size,(uint)size));
                        cursor+=size;digest.AppendData(span);
                        if(output!=null)output.Write(span);
                        if(full&&cursor>=showAt){
                            Quiet();showAt+=8L<<30;
                            Console.WriteLine($"Creating baseline {cursor}/{payload.Length} at {clock.Elapsed}");
                        }
                    }
                    output?.Flush(true);
                    return new(payload.Depot,payload.Name,cursor,digest.GetHashAndReset(),parts.ToArray());
                }
                before.Add(Simulate(previous,true));after.Add(Simulate(target,false));items++;
            }
            var choice=AsaCatalog.Pick(after.Select(f=>f.Depot).Distinct());
            TransferPlan Make(uint build,List<Payload> files)=>new(choice,build,choice.Items.Select((p,i)=>new Published(p,build+(ulong)i,
                files.Where(f=>f.Depot==p.Depot).Sum(f=>f.Length),1000,"public")).ToArray(),files.ToArray(),[]);
            var a=Make(301,before);var b=Make(502,after);
            File.WriteAllText(lib.Acf,Handover.Metadata(a,owner));
            AsaList Scan(TransferPlan snapshot)=>AsaFiles.Inspect(new(AsaInstall.Read(lib)!,[],
                snapshot.Files.Where(f=>AsaWrite.Asset(f.Name,f.Length))
                    .Select(f=>new AsaPackage(Path.GetFileName(f.Name),f.Length,f.Digest,f.Depot)).ToArray()),default);
            if(packed){
                var small=AsaFiles.Apply(Scan(a),AsaAction.Quick,[lib],job);
                var large=AsaFiles.Apply(Scan(a),AsaAction.Space,[lib],job);
                var remaining=Scan(a);
                Console.WriteLine($"Before patch on isolated copy. WOF {small.Changed} saved {small.Saved} B. Sparse saved {large.Saved} B.");
                Assert(small.Changed>0&&remaining.Select(AsaAction.Quick).Length==0&&remaining.Select(AsaAction.Space).Length==0,
                    "no unneeded compression pass");
            }
            var set=PatchSet.Compare(a,b,x=>PatchSet.OnDisk(lib,x));
            if(packed){
                long direct=set.Changes.Sum(e=>e.Local?.Bytes??0);
                long previous=set.Changes.Sum(e=>e.Delta?.Wire??e.Next?.Chunks.Sum(c=>(long)c.CompressedLength)??0);
                Console.WriteLine($"Verified side-file candidates {direct} B, network before {previous} B, now {set.Network} B.");
                Assert(direct>0&&previous>set.Network,"reuse verified blocks from compressed packages");
            }
            if(!packed&&!refresh)Console.WriteLine($"Side-file reuse {set.Changes.Sum(e=>e.Local?.Bytes??0)} B");
            Assert(items==(scale||full?45:names.Length),"coverage of selected history");
            if(full){
                var expected=PatchSet.Compare(old,latest,f=>f.Length);
                Assert(set.Logical==expected.Logical&&set.Network==expected.Network&&set.Reuse==expected.Reuse&&
                    set.Changes.Length==expected.Changes.Length,"full coverage and equivalent routing");
            }
            Console.WriteLine($"Model {scale}, count {items}, target {set.Logical} B, compact {set.Changes.Count(e=>e.Delta!=null)}, reused {reused} B, stand-in {substitute} B, estimated peak {set.Peak} B.");
            Task<int> Read(uint depot,DepotManifest.ChunkData chunk,byte[] data,CancellationToken ct){
                int n=(int)chunk.UncompressedLength;string hash=Convert.ToHexString(chunk.ChunkID!);
                if(scale)StandIn(simulated[hash],data.AsSpan(0,n));
                else{
                    var (source,offset)=refs[hash];Bytes.Read(source,offset,data.AsSpan(0,n));
                }
                Interlocked.Add(ref wire,chunk.CompressedLength);Interlocked.Add(ref download,n);
                return Task.FromResult(n);
            }
            if(refresh){
                long moved=set.Changes.Sum(x=>x.Delta?.Moved??0);
                Console.WriteLine($"Old and new manifests share {moved} bytes at changed offsets");
                Assert(moved>1L<<30,"require a map with a substantial relocation to interrupt");
                var staging=new Library(Path.Combine(fixture,"new-download"),AsaInstall.Id);
                Directory.CreateDirectory(staging.Apps);
                var policy=new Safety(64L<<20,2);
                var from=new Dictionary<DepotManifest.ChunkData,string>(ReferenceEqualityComparer.Instance);
                foreach(var file in a.Files)foreach(var chunk in file.Chunks)from.Add(chunk,file.Name);
                var reads=a.Files.ToDictionary(f=>f.Name,f=>SingleFile.OpenStable(PathRules.FileUnder(lib.Game,f.Name)));
                Task<int> FetchOld(uint depot,DepotManifest.ChunkData chunk,byte[] data,CancellationToken token){
                    int n=checked((int)chunk.UncompressedLength);
                    Bytes.Read(reads[from[chunk]],(long)chunk.Offset,data.AsSpan(0,n));return Task.FromResult(n);
                }
                void Idle()=>installed.CheckIdle(SteamFiles.Libraries(client));
                try{
                    new Transfer(staging,a,job,policy,FetchOld,Idle,owner:owner).RunAsync().GetAwaiter().GetResult();
                }finally{foreach(var input in reads.Values)input.Dispose();}
                var path=PathRules.FileUnder(staging.Stage,b.Files.Single(f=>f.Length>4L<<30).Name);
                Stamp volume;
                using(var original=PatchStore.At(path,readOnly:true))volume=PatchStore.Identity(original,path);
                Console.WriteLine("Prepared isolated release before a Steam build switch at "+clock.Elapsed);
                using(var cut=new Job(m=>{
                    if(m.Title==L.S("Сверяю загрузку с новой версией")&&m.Done>(256L<<20)){
                        Console.WriteLine($"Relocation checkpoint {m.Done} of {m.Total}");
                        throw new Interrupted27();
                    }
                })){
                    try{
                        new Transfer(staging,b,cut,policy,Read,Idle,owner:owner).RunAsync().GetAwaiter().GetResult();
                        throw new InvalidDataException("Missed relocation interruption");
                    }catch(Interrupted27){Console.WriteLine("Stopped during local block relocation at "+clock.Elapsed);}
                }
                var result=new Transfer(staging,b,job,policy,Read,Idle,owner:owner).RunAsync().GetAwaiter().GetResult();
                Assert(download>0&&download<b.Logical/3,"local transfer reused the bulk of the staged file");
                Handover.Publish(staging,b,owner,result.Receipts,job,Idle);
                Assert(PatchIndex.Matches(b,AsaInstall.Read(staging)!),"registered only the upgraded build");
                foreach(var (key,source) in sources){
                    string current=PathRules.FileUnder(staging.Game,key);
                    using var output=PatchStore.At(current,readOnly:true);
                    if(source.Length>4L<<30)Assert(PatchStore.Identity(output,current)==volume,"large file reused in place");
                    Assert(Bytes.Check(output,output.Length,HashAlgorithmName.SHA256)==Bytes.Check(source,source.Length,HashAlgorithmName.SHA256),"fresh install "+key);
                }
                Assert(PatchLedger.Digest(installed.Lib.Acf)==acf,"original client unchanged");
                Console.WriteLine($"PASS release changed during first install. Files {items}, logical {set.Logical}, reused {set.Logical-download} B, fetched from copies {download} B, estimated wire {wire} B. Time {clock.Elapsed}.");
                return;
            }
            PatchTransaction.Preflight(lib,set,default);
            long peak=0,observations=0;
            long initial=before.Sum(f=>Storage.Round(Storage.Allocated(Path.Combine(lib.Game,f.Name)),4096));
            void Observe(){
                long delta=Directory.EnumerateFiles(lib.Work,"*",SearchOption.AllDirectories).Sum(f=>Storage.Round(Storage.Allocated(f),4096))+
                    before.Sum(f=>Storage.Round(Storage.Allocated(Path.Combine(lib.Game,f.Name)),4096))-initial;
                peak=Math.Max(peak,delta);
                observations++;
            }
            void Checkpoint(string p,int i,int step){
                if(!full||p!="Committed"||step%128!=0)return;
                // File handles remain exclusive between prepare and commit. Some
                // Windows versions disallow querying their allocation by name.
                try{Observe();}catch(IOException e)when((e.HResult&0xffff)==32){}
                catch(System.ComponentModel.Win32Exception e)when(e.NativeErrorCode==32){}
                Console.WriteLine($"Window {i+1}/{items} step {step}, sampled extra bytes {peak}, elapsed {clock.Elapsed}");
            }
            if(automatic){
                Assert(packed&&!full&&!scale&&lib.Root!=installed.Lib.Root&&lib.Root.StartsWith(dir+"\\",StringComparison.OrdinalIgnoreCase),"isolated target");
                var vault=new AsaVault(Path.Combine(lib.Root,"scope.dat"));
                var initialGame=AsaInstall.Read(lib)!;
                var consent=AsaEnrollment.Plan(initialGame,vault,AsaMode.Automatic,5*AsaConsent.GB,Quiet);
                consent.Apply(vault,FakeLogin(owner),Quiet);
                PatchIndex.SaveCurrent(lib,a);
                var target=new ReleaseInfo(b.Build,b.Depots,AsaInstall.Id);
                var signal=AsaAutomatic.Probe(consent.Target,[lib],()=>false,()=>false,(_,_)=>Task.FromResult(target),default).GetAwaiter().GetResult();
                Assert(signal.Phase==AsaPhase.Ready,"eligible isolated update");
                Console.WriteLine("Automatic preflight accepted. Simulated sign-in and local block delivery only.");
                var result=AsaAutomatic.Install(vault,consent.Target,initialGame,target,dir,job,Quiet,
                    (login,ct)=>Task.FromResult(Source27(b,Read,login.Owner)),3).GetAwaiter().GetResult();
                Assert(result.Phase==AsaPhase.Applied&&result.Quote?.Network==set.Network&&result.Quote.Required==set.Recommended,"automatic completion "+result.Phase);
                Assert(vault.Load()?.Last?.Download==wire,"history on disk");
                var saved=vault.Forget(vault.Load()!,false);
                Assert(AsaEnrollment.Restore(AsaInstall.Read(lib)!,vault,saved,Quiet),"previous update setting restored");
                Console.WriteLine($"Automatic installed {result.Quote!.To}, network estimate {wire}, recommended with reserve {set.Recommended}. Verifying SHA-256.");
            }else{
            using(var ledger=PatchLedger.Begin(lib,set,PatchLedger.Digest(lib.Acf))){
                try{
                    new PatchTransaction(ledger,job,Quiet,(p,i,s)=>{
                        Checkpoint(p,i,s);
                        if(p=="Writing"&&s>=(scale?0:full?192:48))throw new Interrupted27();
                    }).Forward(b,owner,Read,()=>{});
                    throw new Exception("Missed mid-write interruption");
                }catch(Interrupted27){Observe();Console.WriteLine("Stopped midway through a write. Reopening from disk.");}
            }
            using(var reopened=PatchLedger.Open(lib)){
                var tx=new PatchTransaction(reopened,job,Quiet,(p,i,s)=>{
                    Checkpoint(p,i,s);
                    if(p is "advanced" or "armed"){Observe();if(p=="advanced")Console.WriteLine($"Forward {i+1}/{items} at {clock.Elapsed}");}
                });
                if(packed||full)tx.Forward(b,owner,Read,()=>{if(PatchLedger.Digest(installed.Lib.Acf)!=acf)throw new IOException("Source changed");});
                else try{tx.Forward(b,owner,Read,()=>throw new Interrupted27());throw new Exception("No precommit guard");}
                catch(Interrupted27){Observe();Console.WriteLine("All target hashes verified before commit.");}
            }
            }
            if(!scale){
                foreach(var (key,source) in sources){
                    if(full){Quiet();Console.WriteLine($"Comparing SHA-256 {Path.GetFileName(key)} at {clock.Elapsed}");}
                    using var file=SingleFile.OpenStable(Path.Combine(lib.Game,key));
                    Assert(Bytes.Check(file,file.Length,HashAlgorithmName.SHA256)==Bytes.Check(source,source.Length,HashAlgorithmName.SHA256),"exact shipped file "+key);
                }
            }
            if(full){
                var done=AsaInstall.Read(lib)!;
                Assert(!PatchLedger.Pending(lib)&&PatchIndex.Matches(b,done)&&PatchIndex.Matches(PatchIndex.Installed(dir,done,default),done),
                    "final receipt in detached fixture");
                Assert(wire==set.Network&&peak<=set.Peak&&PatchLedger.Digest(installed.Lib.Acf)==acf,"traffic, allocation, unchanged source");
                Console.WriteLine($"PASS full mirror. Files {items}, target {set.Logical} bytes, {reused} local, {substitute} synthetic old bytes. Wire estimate {wire} bytes. Peak at {observations} checkpoints {peak}, planned {set.Peak} bytes. SHA-1, SHA-256, recovery and receipt OK. Time {clock.Elapsed}.");
                return;
            }
            if(packed){
                Assert(!PatchLedger.Pending(lib)&&PatchIndex.Matches(b,AsaInstall.Read(lib)!),"committed only to detached fixture");
                var current=Scan(b);
                Assert(current.Select(AsaAction.Restore).Length>0,"recompression of changed WOF files");
                Console.WriteLine($"Patched on copy, savings {current.Saved} B. Restoring full allocation on the copy only.");
                var restored=AsaFiles.Apply(current,AsaAction.Restore,[lib],job);
                Assert(restored.Changed>0&&Scan(b).Select(AsaAction.Restore).Length==0,"WOF restored after successful update");
                foreach(var file in b.Files)PatchTransaction.Verify(Path.Combine(lib.Game,file.Name),file,null,default);
                Assert(PatchLedger.Digest(installed.Lib.Acf)==acf&&wire==set.Network&&peak<=set.Peak,"baseline, traffic and budget");
                string extra=automatic?"Automatic mode.":$"Peak at checkpoints {peak} B.";
                Console.WriteLine($"PASS packed mirror. {items} files, {set.Logical} B, {reused} B local, {substitute} B synthetic old. Wire equivalent {wire} B. {extra} Verified target SHA-1, SHA-256, metadata, WOF restore. Time {clock.Elapsed}.");
                return;
            }
            using(var reverse=PatchLedger.Open(lib)){
                try{new PatchTransaction(reverse,job,()=>{},(p,i,s)=>{
                    if(p=="Writing")throw new Interrupted27();
                }).Undo();throw new Exception("Missed reverse interruption");}catch(Interrupted27){Observe();}
            }
            using(var resumed=PatchLedger.Open(lib)){
                new PatchTransaction(resumed,job,()=>{},(p,i,s)=>{if(p=="reverted"){Observe();Console.WriteLine($"Rollback {i+1} at {clock.Elapsed}");}}).Undo();
            }
            foreach(var file in a.Files)PatchTransaction.Verify(Path.Combine(lib.Game,file.Name),file,null,default);
            Assert(!PatchLedger.Pending(lib)&&AsaInstall.Read(lib)!.Build==301,"complete reversal");
            Assert(PatchLedger.Digest(installed.Lib.Acf)==acf,"Steam unchanged");
            Assert(wire==set.Network&&peak<=set.Peak,"single download and peak below budget");
            Console.WriteLine($"PASS {(scale?"1:1024 simulated":"full-size packages")}, files {items}, target {set.Logical} B. Read instead of network {download} B / wire {wire} B. Observed checkpoint peak {peak} B, conservative budget {set.Peak} B. Verified forward, reopened, verified rollback. Time {clock.Elapsed}.");
        }finally{
            foreach(var input in sources.Values)input.Dispose();
            EndFixture(dir,fixture);
        }
    }
}
