namespace ArkLite.Delta;

// The only data that may be edited in place are allowlisted, authenticated data packs.
// Small files and binaries use atomic replacement with the previous object held aside.
// The .acf is the LAST commit point. Until then a rollback never needs the network.
internal sealed class PatchTransaction(PatchLedger book,Job job,Action quiet,Action<string,int,int>? trace=null)
{
    readonly PatchSet plan=book.Plan;
    readonly Library lib=book.Library;
    string expectedRecord=book.Header.Acf;
    long nextCheck;
    long done,total,highWater;
    int position,fileCount;
    readonly object meterLock=new();
    int index;
    internal string? LastFile {get;private set;}
    void Trace(string text,int step=0)=>trace?.Invoke(text,index,step);
    void Guard(bool now=false)
    {
        job.WaitAsync().GetAwaiter().GetResult();
        if(now||Environment.TickCount64>=Volatile.Read(ref nextCheck)){
            lock(book){
                if(!now&&Environment.TickCount64<nextCheck)return;
                quiet();
                if(PatchLedger.Digest(lib.Acf)!=expectedRecord)throw PatchCommit.Busy();
                Volatile.Write(ref nextCheck,Environment.TickCount64+1300);
            }
        }
    }
    // Keep one bar across local inspection, transfer, updating, and final verification.
    // Weighted work is not a byte count. The UI displays time, files and disk free.
    void Report(string title,string name,long current,bool rightAway=false)
    {
        Guard();
        if(!job.Due&&!rightAway)return;
        lock(meterLock){
            highWater=Math.Max(highWater,current);
            job.Report(new(title,Path.GetFileName(name),highWater,total,Files:Math.Min(fileCount,Volatile.Read(ref position)+1),
                Unit:ProgressUnit.Patch,FreeDisk:lib.Free,FileTotal:fileCount,Elapsed:job.ActiveSeconds),rightAway);
        }
    }
    void Progress(string title,Edit edit,long current,long max,bool force=false)
    {
        Guard();
        if(!job.Due&&!force)return;
        long complete=done+(long)(4*edit.Size*Math.Clamp((double)current/Math.Max(1,max),0,1));
        Report(title,edit.Name,complete,force);
    }
    internal static void Verify(string path,Payload expected,Stamp? stamp,CancellationToken ct,Action<long>? tick=null)
    {
        using var file=PatchStore.At(path,stamp,readOnly:true,sequential:true);
        VerifyStream(file,expected,ct,tick);
    }
    static void VerifyStream(FileStream file,Payload expected,CancellationToken ct,Action<long>? tick)
    {
        if(file.Length!=expected.Length||!(file.Length==0&&expected.Digest.All(b=>b==0))&&
           Bytes.Check(file,file.Length,HashAlgorithmName.SHA1,ct,tick)!=Convert.ToHexString(expected.Digest))
            throw new InvalidDataException(L.S("Ошибка проверки загрузки файла ")+Path.GetFileName(expected.Name));
    }
    internal static void Preflight(Library lib,PatchSet plan,CancellationToken ct)
    {
        if(!lib.IsAsa)throw PatchLedger.Damaged();
        PathRules.RequireNtfs(lib.Game);
        Storage.RequireSpace(lib.Game,plan.Peak);
        foreach(var file in plan.Before.Files){
            ct.ThrowIfCancellationRequested();
            string path=PathRules.FileUnder(lib.Game,file.Name);
            using var f=PatchStore.At(path,readOnly:true);
            if(f.Length!=file.Length)throw PatchStore.Changed();
        }
        foreach(var edit in plan.Changes){
            ct.ThrowIfCancellationRequested();
            string path=PathRules.FileUnder(lib.Game,edit.Name);
            PathRules.CheckNoLinks(path);
            if(edit.Old==null){
                if(File.Exists(path)||Directory.Exists(path))throw PatchStore.Changed();
            }else{
                if((File.GetAttributes(path)&(FileAttributes.Encrypted|FileAttributes.Compressed|FileAttributes.ReadOnly))!=0)
                    throw PatchStore.Changed();
                if(edit.Delta!=null){
                    if(!Edit.Suitable(edit.Old,edit.Next)||Storage.Mode(path)!=null)throw PatchStore.Changed();
                    using var exclusive=PatchStore.At(path);
                    if(exclusive.Length!=edit.Old.Length||exclusive.Length-PatchStore.Allocation(exclusive)>edit.Expansion)
                        throw PatchStore.Changed();
                }
            }
        }
    }
    static Stamp? ObjectAt(string path)
    {
        PathRules.CheckNoLinks(path);
        if(Directory.Exists(path))throw PatchStore.Changed();
        if(!File.Exists(path))return null;
        using var file=PatchStore.At(path,readOnly:true);
        return PatchStore.Identity(file,path);
    }
    // Both the pre-rename and post-rename states can be reopened after process death.
    void Swap(Edit edit,PatchProof proof,bool forward)
    {
        string game=book.Target(edit),stage=book.Slot(index,".data"),backup=book.Slot(index,".old");
        var id=ObjectAt(game);var staged=ObjectAt(stage);var held=ObjectAt(backup);
        bool before=id==proof.Original&&staged==proof.Stage&&held==null;
        bool after=id==proof.Stage&&held==proof.Original&&staged==null;
        // Windows ReplaceFile merges alternate streams and can silently unpack a WOF
        // object, including its backup. Swap packages by same-volume renames instead.
        // A power loss between them leaves both verified objects in the ledger.
        bool rename=edit.Old!=null&&edit.Next!=null&&
            (AsaWrite.Asset(edit.Name,edit.Old.Length)||AsaWrite.Asset(edit.Name,edit.Next.Length));
        bool between=rename&&id==null&&held==proof.Original&&staged==proof.Stage;
        if(!before&&!after&&!between)throw PatchLedger.Damaged();
        if(edit.Old is {} original)Verify(before?game:backup,original,proof.Original,job.Token);
        if(edit.Next is {} next)Verify(after?game:stage,next,proof.Stage,job.Token);
        Guard(true);
        if(rename){
            if(forward&&before){File.Move(game,backup,false);Trace("retained");}
            if(!forward&&after){File.Move(game,stage,false);Trace("unstaged");}
            if(forward&&!after)File.Move(stage,game,false);
            if(!forward&&!before)File.Move(backup,game,false);
        }else if(forward&&before){
            if(originalMissing()){
                var directory=Path.GetDirectoryName(game)!;
                PathRules.CheckNoLinks(directory);Directory.CreateDirectory(directory);PathRules.CheckNoLinks(directory);
                File.Move(stage,game,false);
            }else if(edit.Next==null)File.Move(game,backup,false);
            else File.Replace(stage,game,backup,false);
        }else if(!forward&&after){
            if(originalMissing())File.Move(game,stage,false);
            else if(edit.Next==null)File.Move(backup,game,false);
            else File.Replace(backup,game,stage,false);
        }
        Trace("swap");
        if(ObjectAt(game)!=(forward?proof.Stage:proof.Original))throw PatchLedger.Damaged();
        bool originalMissing()=>edit.Old==null;
    }
    // Reapply only this launcher's previous compression, on a verified temporary
    // package. Skipping it when space is tight never increases the quoted peak.
    void Repack(string stage,Payload next,PatchProof proof)
    {
        if(proof.Repack is not {} mode||!AsaWrite.Small(next.Name,next.Length)||Storage.Mode(stage)!=null||
            lib.Free<next.Length+SingleFile.Padding+Storage.Reserve)return;
        Guard(true);
        using var file=PatchStore.At(stage,proof.Stage,readOnly:true,sequential:true);
        var prior=Storage.Allocated(stage);
        if(!Storage.Pack(file.SafeFileHandle,mode))return;
        if(Storage.Allocated(stage)>=prior)Storage.Restore(file.SafeFileHandle);
        VerifyStream(file,next,job.Token,_=>Guard());
        Trace("repacked");
    }
    void Prepare(Edit edit,PatchProof proof,FetchBlock fetch,int parallel)
    {
        var title=L.S("Подготовка обновления");
        Progress(title,edit,0,1,true);
        void Fill(FileStream destination,long prior){
            using var source=edit.Local==null?null:PatchStore.At(book.Target(edit),proof.Original,readOnly:true);
            string label=source==null?L.S("Скачать из Steam"):title;
            PatchChunks.Fill(destination,prior,edit,fetch,job,parallel,
                (bytes,length)=>Progress(label,edit,length+bytes,Math.Max(1,length)*8),source);
        }
        if(edit.Delta is {} delta){
            var f=book.Target(edit);
            if(!Edit.Suitable(edit.Old,edit.Next)||Storage.Mode(f)!=null)throw PatchStore.Changed();
            new Engine(delta,book.Store(edit,proof),(n,t)=>Progress(title,edit,n,8*t),charge:job.Pace).Stage(Fill,job.Token);
        }else{
            if(edit.Old!=null)Verify(book.Target(edit),edit.Old,proof.Original,job.Token,n=>Progress(title,edit,n,8*edit.Old.Length));
            if(edit.Next is {} file){
                string stage=book.Slot(index,".data");
                if(Storage.Mode(stage)==null){
                    using var temp=PatchStore.At(stage,proof.Stage);
                    if(temp.Length>file.Length)throw PatchLedger.Damaged();
                    Storage.RequireSpace(stage,Math.Max(0,file.Length-PatchStore.Allocation(temp))+(4L<<20));
                    Fill(temp,temp.Length);
                }else if(proof.Repack!=Storage.Mode(stage))throw PatchLedger.Damaged();
                Verify(stage,file,proof.Stage,job.Token);
                Repack(stage,file,proof);
            }
        }
        Guard(true);
        Trace("staged");
        book.Record(index,PatchPhase.Armed);
        Trace("armed");
    }
    void Write(Edit edit,PatchProof proof,bool forward)
    {
        string title=forward?L.S("Обновляю файлы игры"):L.S("Возврат прежней версии");
        Progress(title,edit,forward?1:0,4,true);
        Guard(true);
        if(edit.Delta is {} delta){
            var path=book.Target(edit);
            if(!Edit.Suitable(edit.Old,edit.Next)||Storage.Mode(path)!=null)throw PatchStore.Changed();
            if(proof.Sparse&&!File.GetAttributes(path).HasFlag(FileAttributes.SparseFile))throw PatchStore.Changed();
            var engine=new Engine(delta,book.Store(edit,proof),(n,t)=>Progress(title,edit,forward?t+3*n:n,forward?4*t:t),proof.Sparse,job.Pace);
            engine.Run(forward,(point,k)=>{
                if(point==Point.Ready)Guard();
                if(trace!=null)Trace(point.ToString(),k);
            },job.Token,trimRedo:forward);
            if(!forward&&proof.Sparse)PatchCommit.SparseReceipt(book,edit,proof);
        }else Swap(edit,proof,forward);
        done+=4*edit.Size;
        Report(title,edit.Name,done,true);
        position++;
        Trace("written");
    }
    void VerifyAll(List<FileStream> locks,int parallel=1)
    {
        string title=L.S("Проверяю установку");
        long amount=0;position=0;fileCount=plan.After.Files.Length;
        string? failed=null;
        ValueTask VerifyOne(Payload file,CancellationToken ct){
            ct.ThrowIfCancellationRequested();
            try{
                Guard();
                string path=PathRules.FileUnder(lib.Game,file.Name);
                // Keep every verified file read-only through publication, including
                // the interval between a faster worker finishing and its peer.
                var locked=PatchStore.At(path,readOnly:true,sequential:true);
                lock(locks)locks.Add(locked);
                long credited=0;
                VerifyStream(locked,file,ct,n=>{
                    job.Pace(n-credited);
                    long progress=Interlocked.Add(ref amount,n-credited);credited=n;
                    Report(title,file.Name,done+progress);
                });
                Interlocked.Add(ref amount,file.Length-credited);
                Interlocked.Increment(ref position);
                return ValueTask.CompletedTask;
            }catch{Interlocked.CompareExchange(ref failed,file.Name,null);throw;}
        }
        try{
            if(parallel>1&&Hashing.CanReadPair(lib.Game,plan.After.Logical))
                Parallel.ForEachAsync(plan.After.Files,new ParallelOptions{MaxDegreeOfParallelism=2,CancellationToken=job.Token},VerifyOne)
                    .GetAwaiter().GetResult();
            else foreach(var file in plan.After.Files)VerifyOne(file,job.Token).GetAwaiter().GetResult();
        }finally{LastFile=failed??plan.After.Files.LastOrDefault()?.Name;}
        foreach(var removed in plan.Changes.Where(e=>e.Next==null))
            if(ObjectAt(book.Target(removed))!=null)throw PatchLedger.Damaged();
        Report(title,L.S("Готово"),done+amount,true);
    }
    // Only the SHA-verified Steam release for this session is accepted on continue.
    internal void Forward(TransferPlan authorized,ulong owner,FetchBlock fetch,Action recheck,int parallel=4)
    {
        expectedRecord=book.Header.Acf;
        if(book.Position.Phase is not (PatchPhase.Receiving or PatchPhase.Armed or PatchPhase.Publishing)||
           PatchIndex.Id(authorized)!=book.Header.NewIndex)throw PatchLedger.Damaged();
        Guard(true);
        PatchCommit.Check(AsaInstall.Read(lib)??throw PatchCommit.Busy(),owner,plan.After.Build);
        var locks=new List<FileStream>();
        try{
        using(var hold=PatchStore.At(lib.Acf,readOnly:true)){
            position=book.Position.Index;fileCount=plan.Changes.Length;
            done=4*plan.Changes.Take(position).Sum(e=>e.Size);total=4*plan.Units+plan.After.Logical;
            highWater=done;
            while(book.Position.Index<plan.Changes.Length){
                Guard(true);
                index=book.Position.Index;
                var edit=plan.Changes[index];LastFile=edit.Name;
                var proof=book.Proof(index,book.Position.Phase==PatchPhase.Receiving);
                if(book.Position.Phase==PatchPhase.Receiving)Prepare(edit,proof,fetch,parallel);
                if(book.Position.Phase!=PatchPhase.Armed)throw PatchLedger.Damaged();
                Write(edit,proof,true);
                book.Record(index+1,PatchPhase.Receiving);
                Trace("advanced");
            }
            VerifyAll(locks,parallel);Trace("verified");
            recheck();Guard(true);
        }
        PatchCommit.Publish(book,owner,()=>Guard(true),s=>Trace(s));
        }finally{foreach(var file in locks)file.Dispose();}
        Trace("published");
        FinishPublished(true);
    }
    internal bool FinalizeReceipts()=>FinishPublished(false);
    bool FinishPublished(bool verifiedNow)
    {
        quiet();
        if(book.Position.Phase is PatchPhase.Publishing or PatchPhase.Complete){
            using var hold=PatchStore.At(lib.Acf,readOnly:true);
            if(!PatchCommit.IsPublished(book)){
                if(book.Position.Phase==PatchPhase.Complete)throw PatchLedger.Damaged();
                return false;
            }
            var locks=new List<FileStream>();
            try{
                // A restarted process cannot trust that the target bytes are still
                // intact. Keep all rollback data until verification succeeds again.
                if(!verifiedNow){
                    expectedRecord=PatchLedger.Digest(lib.Acf);
                    done=highWater=0;total=plan.After.Logical;
                    VerifyAll(locks);
                    Guard(true);
                }
                if(book.Position.Phase==PatchPhase.Publishing)PatchCommit.Confirm(book);
                PatchCommit.SaveReceipts(book);
            }finally{foreach(var file in locks)file.Dispose();}
        }else if(book.Position.Phase!=PatchPhase.Reverted)return false;
        book.Finish();return true;
    }
    internal void Undo()
    {
        if(FinalizeReceipts())return;
        using var hold=PatchStore.At(lib.Acf,readOnly:true);
        expectedRecord=PatchCommit.ForRollback(book);
        Guard(true);
        fileCount=book.Position.Index+(book.Position.Phase is PatchPhase.Armed or PatchPhase.Reversing?1:0);
        total=4*plan.Changes.Take(fileCount).Sum(e=>e.Size);
        position=0;done=highWater=0;
        if(book.Position.Phase is PatchPhase.Receiving or PatchPhase.Publishing)
            book.Record(book.Position.Index,PatchPhase.Returning,book.Position.FinalHash);
        while(true){
            Guard(true);
            if(book.Position.Phase==PatchPhase.Returning){
                if(book.Position.Index<plan.Changes.Length)book.Retire(book.Position.Index);
                if(book.Position.Index==0)break;
                book.Record(book.Position.Index-1,PatchPhase.Reversing,book.Position.FinalHash);
            }else if(book.Position.Phase==PatchPhase.Armed)
                book.Record(book.Position.Index,PatchPhase.Reversing,book.Position.FinalHash);
            if(book.Position.Phase!=PatchPhase.Reversing)throw PatchLedger.Damaged();
            index=book.Position.Index;
            var edit=plan.Changes[index];LastFile=edit.Name;
            Write(edit,book.Proof(index),false);
            book.Record(index,PatchPhase.Returning,book.Position.FinalHash);
            Trace("reverted");
        }
        book.Record(0,PatchPhase.Reverted,book.Position.FinalHash);book.Finish();
    }
}
