using System.Security.Cryptography;
using static ArkLite.Delta.PatchStore;

namespace ArkLite.Delta;

internal delegate void FillCache(FileStream cache,long prior);
internal enum Point { Staged, Filling, Ready, Writing, Flushed, Committed, Verified }
internal delegate void Trace(Point point,int step);
internal readonly record struct Measurement(long Peak,long Input,long Write,int Steps,long Carried);

internal static class Bytes
{
    internal static void Read(FileStream f,long pos,Span<byte> data)
    {
        while(!data.IsEmpty) {
            int n=RandomAccess.Read(f.SafeFileHandle,data,pos);
            if(n==0)throw new EndOfStreamException();
            data=data[n..];pos+=n;
        }
    }
    internal static string Check(FileStream f,long length,HashAlgorithmName kind,CancellationToken ct=default,
        Action<long>? tick=null,Action<long,ReadOnlyMemory<byte>>? inspect=null)
    {
        using var h=IncrementalHash.CreateHash(kind);
        var pool=System.Buffers.ArrayPool<byte>.Shared;
        var data=pool.Rent((int)Math.Clamp(length,4096,2<<20));
        try{
            for(long start=0;start<length;start+=data.Length){
                ct.ThrowIfCancellationRequested();
                tick?.Invoke(start);
                int n=(int)Math.Min(length-start,data.Length);
                Read(f,start,data.AsSpan(0,n));h.AppendData(data,0,n);
                inspect?.Invoke(start,data.AsMemory(0,n));
            }
        }finally{pool.Return(data);}
        return Convert.ToHexString(h.GetHashAndReset());
    }
    internal static void Write(FileStream f,long pos,ReadOnlySpan<byte> bytes)
        =>RandomAccess.Write(f.SafeFileHandle,bytes,pos);
}

internal sealed class Engine(Plan plan,PatchStore box,Action<long,long>? progress=null,bool sparse=false,Action<long>? charge=null)
{
    // Disk requirement is independent of the original file. Reserve is a guard, not disk occupied.
    internal const long Reserve=3L<<30;
    readonly byte[] buffer=new byte[plan.BufferSize];
    long baseline=-1,peak,input,written,carried;
    int steps;

    internal void Stage(FillCache fetch,CancellationToken ct=default,long? freeForTest=null,Trace? trace=null)
    {
        ct.ThrowIfCancellationRequested();
        using var file=box.Open(Part.Copy);
        if(file.Length!=plan.Before.Length) throw Changed();
        baseline=Allocation(file);
        long expansion=Math.Max(0,file.Length-baseline);
        using var cache=box.Open(Part.Cache);
        using var log=box.Open(Part.Log);
        if(cache.Length>plan.Permanent||log.Length>StateLog.Bytes)throw Changed();
        long budget=checked(plan.Extra+expansion+Reserve+(4L<<20)-Math.Min(Allocation(cache),plan.Permanent));
        long available=Math.Min(box.Free,freeForTest??long.MaxValue);
        if(available<budget)throw new IOException(L.F($"Нужно освободить ещё {DiskRoom.Missing(budget-available)}"));
        // All disappearing values and all new values are checked and made durable BEFORE touching the copy.
        long existing=cache.Length;
        cache.SetLength(plan.Permanent);
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        foreach(var b in plan.Before.Blocks) {
            ct.ThrowIfCancellationRequested();
            charge?.Invoke(b.Size);
            progress?.Invoke(b.Offset,plan.Before.Length+plan.Redo);
            var span=buffer.AsSpan(0,b.Size);
            Bytes.Read(file,b.Offset,span);b.Verify(span);hash.AppendData(span);
            var v=plan.Values[b.Hash];
            if(v.New==null && v.Old!.Value.Offset==b.Offset)Bytes.Write(cache,v.Slot,span);
        }
        if(Convert.ToHexString(hash.GetHashAndReset())!=plan.Before.Digest)
            throw new InvalidDataException(L.S("Данные не совпали с проверочной суммой. Запись остановлена."));
        fetch(cache,existing);input+=plan.Redo;
        if(cache.Length!=plan.Permanent)throw Changed();
        cache.Flush(true);
        // Validate the persisted undo and redo bytes too, before announcing a resumable operation.
        foreach(var v in plan.Values.Values)if(v.UniqueSide) {
            ct.ThrowIfCancellationRequested();
            progress?.Invoke(plan.Before.Length+plan.Redo,plan.Before.Length+plan.Redo);
            ReadChecked(v,cache,v.Slot);
        }
        ct.ThrowIfCancellationRequested();
        new StateLog(log,plan,Identity(file,box.Name(Part.Copy)),Identity(cache,box.Name(Part.Cache))).Begin();
        Observe(file,cache,log);
        trace?.Invoke(Point.Staged,0);
    }
    internal Measurement Run(bool forward=true,Trace? trace=null,CancellationToken ct=default,bool trimRedo=false)
    {
        ct.ThrowIfCancellationRequested();
        using var file=box.Open(Part.Copy);
        using var cache=box.Open(Part.Cache);
        using var ledger=box.Open(Part.Log);
        if(cache.Length!=plan.Vault && cache.Length!=plan.Permanent && cache.Length!=plan.Undo || file.Length>plan.Length ||
            file.Length<Math.Min(plan.Before.Length,plan.After.Length)) throw PatchLedger.Damaged();
        var state=new StateLog(ledger,plan,Identity(file,box.Name(Part.Copy)),Identity(cache,box.Name(Part.Cache)));
        state.Load();
        bool terminal=!state.Current.Prepared && state.Current.Cut==plan.Steps;
        if(!terminal && cache.Length<plan.Permanent)throw PatchLedger.Damaged();
        if(state.Current.Prepared || state.Current.Cut!=0 && state.Current.Cut!=plan.Steps){
            if(cache.Length!=plan.Vault || file.Length!=plan.Length)throw PatchLedger.Damaged();
        }
        // On opening a partial job do not assume its bytes survived just because the header did.
        int committed=forward?state.Current.Cut:plan.Steps-state.Current.Cut;
        if(committed>0)progress?.Invoke(plan.Length+Math.Min(plan.Length,(long)committed*plan.Width),3*plan.Length);
        VerifyInventory(file,cache,state.Current,forward,ct);
        int finish=forward?plan.Steps:0;
        if(baseline<0)baseline=box.Rounded(plan.Before.Length);
        if(state.Current.Prepared || state.Current.Cut!=finish){
            long gap=checked(plan.Length-file.Length+plan.Vault-cache.Length+(8L<<20)-box.Free);
            if(gap>0)throw new IOException(L.F($"Нужно освободить ещё {DiskRoom.Missing(gap)}"));
            if(cache.Length!=plan.Vault){cache.SetLength(plan.Vault);cache.Flush(true);}
            // Rollback is a durable, one-way state in the outer ledger. It reads
            // old and shared blocks only. Reconstructing new-only slots would fail
            // recovery needlessly if a recently downloaded block has been damaged.
            if(file.Length!=plan.Length){file.SetLength(plan.Length);file.Flush(true);}
        }
        Observe(file,cache,ledger);
        while(state.Current.Prepared || state.Current.Cut!=finish){
            ct.ThrowIfCancellationRequested();
            int k=state.Current.Prepared?state.Current.Pending:forward?state.Current.Cut:state.Current.Cut-1;
            if(!state.Current.Prepared){
                var entering=(forward?plan.Start:plan.End).GetValueOrDefault(k);
                if(entering!=null){
                    foreach(var v in entering){
                        ct.ThrowIfCancellationRequested();
                        long pos=(forward?v.Old:v.New)!.Value.Offset;
                        ReadChecked(v,file,pos);
                        Bytes.Write(cache,v.Slot,buffer.AsSpan(0,v.Size));
                        carried+=v.Size;
                        trace?.Invoke(Point.Filling,k);
                    }
                    cache.Flush(true);
                }
                state.Prepare(k);
            }
            // Keep any intentional rate wait outside the guarded write.
            // The caller checks Steam and cancellation again after the wait.
            charge?.Invoke(Math.Min(plan.Width,plan.Length-(long)k*plan.Width));
            trace?.Invoke(Point.Ready,k);
            WriteWindow(file,cache,k,forward,trace,ct);
            file.Flush(true);
            trace?.Invoke(Point.Flushed,k);
            state.Commit(forward?k+1:k);
            steps++;
            Observe(file,cache,ledger);
            trace?.Invoke(Point.Committed,k);
        }
        var target=forward?plan.After:plan.Before;
        long accounted=0;
        if(Bytes.Check(file,target.Length,HashAlgorithmName.SHA1,ct,n=>{
            charge?.Invoke(n-accounted);accounted=n;
            progress?.Invoke(2*plan.Length+n,2*plan.Length+target.Length);
        })!=target.Digest)
            throw new InvalidDataException(L.S("Данные не совпали с проверочной суммой. Запись остановлена."));
        if(file.Length!=target.Length){file.SetLength(target.Length);file.Flush(true);}
        // Only terminal cuts have no live bridge slots. Release this space before the next file.
        long keep=forward&&(trimRedo||cache.Length==plan.Undo)?plan.Undo:plan.Permanent;
        if(cache.Length!=keep){cache.SetLength(keep);cache.Flush(true);}
        Observe(file,cache,ledger);
        trace?.Invoke(Point.Verified,finish);
        return new(peak,input,written,steps,carried);
    }
    void Observe(FileStream copy, FileStream cache, FileStream journal)
    {
        long used=Allocation(copy)+Allocation(cache)+Allocation(journal);
        peak=Math.Max(peak,used-baseline);
    }
    void ReadChecked(Value v,FileStream f,long offset)
    {
        var span=buffer.AsSpan(0,v.Size);Bytes.Read(f,offset,span);v.Example.Verify(span);
    }
    // For an open step neither the old nor new data WITHIN the window is trusted.
    // With a committed cut the uncertain region is empty. Both paths work in reverse.
    void ReadValue(Value v,FileStream file,FileStream cache,long left,long right)
    {
        var (fromCache,offset)=v.Locate(left,right);
        ReadChecked(v,fromCache?cache:file,offset);
    }
    void VerifyInventory(FileStream file,FileStream cache,Step state,bool forward,CancellationToken ct)
    {
        long left=(long)(state.Prepared?state.Pending:state.Cut)*plan.Width;
        long right=left+(state.Prepared?plan.Width:0);
        long count=0;
        foreach(var v in plan.Values.Values) {
            ct.ThrowIfCancellationRequested();
            charge?.Invoke(v.Size);
            progress?.Invoke(plan.Length*count++/Math.Max(1,plan.Values.Count),3*plan.Length);
            if(!forward&&v.Old==null)continue;
            if(!state.Prepared&&state.Cut==plan.Steps&&v.Old==null)ReadChecked(v,file,v.New!.Value.Offset);
            else ReadValue(v,file,cache,left,right);
        }
    }
    void WriteWindow(FileStream file,FileStream cache,int index,bool forward,Trace? trace,CancellationToken ct)
    {
        long left=(long)index*plan.Width,right=left+plan.Width;
        progress?.Invoke(plan.Length+(forward?left:Math.Max(0,plan.Length-right)),3*plan.Length);
        Layout target=forward?plan.After:plan.Before;
        right=Math.Min(right,target.Length);
        if(right<=left)return;
        // Group reads before writes to avoid alternating seeks on slower disks.
        // Only the dirty runs are initialized. Shared anchor bytes must stay
        // readable even if the process dies in the middle of a write.
        var pool=System.Buffers.ArrayPool<byte>.Shared;
        byte[]? window=null;
        List<(int Start,int End)> runs=[];
        try{
            for(int i=target.At(left);i<target.Blocks.Length;i++){
                var b=target.Blocks[i];
                if(b.Offset>=right)break;
                if(plan.Keep.Contains(b.Offset))continue;
                ct.ThrowIfCancellationRequested();
                ReadValue(plan.Values[b.Hash],file,cache,left,left+plan.Width);
                window??=pool.Rent(checked((int)(right-left)));
                long at=Math.Max(left,b.Offset);
                int start=checked((int)(at-left)),end=checked((int)(Math.Min(right,b.End)-left));
                buffer.AsSpan((int)(at-b.Offset),end-start).CopyTo(window.AsSpan(start,end-start));
                if(runs.Count>0&&runs[^1].End==start)runs[^1]=(runs[^1].Start,end);
                else runs.Add((start,end));
            }
            foreach(var (start,end) in runs){
                for(int i=start;i<end;){
                    ct.ThrowIfCancellationRequested();
                    int n=Math.Min(4<<20,end-i);
                    var span=window.AsSpan(i,n);
                    if(sparse)SparseStream.WriteReplacement(file,left+i,span);
                    else Bytes.Write(file,left+i,span);
                    written+=n;i+=n;
                    trace?.Invoke(Point.Writing,index);
                }
            }
        }finally{
            if(window!=null)pool.Return(window);
        }
    }
}
