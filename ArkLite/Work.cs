namespace ArkLite;

internal enum ProgressUnit { Bytes, Files, Scan, Seconds, Patch }
internal record Meter(string Title,string Detail,long Done=0,long Total=0,long Saved=0,int Files=0,
    ProgressUnit Unit=ProgressUnit.Bytes,long? Network=null,double? Speed=null,double? SecondsLeft=null,long Prior=0,long SampleRam=0,
    long? FreeDisk=null,long MissingDisk=0,int FileTotal=0,double Elapsed=0)
{
    internal double Ratio=>Total<=0?0:Math.Clamp((double)Done/Total,0,1);
    internal double? FileVerification {get;init;}
    internal string SpeedLabel=>Speed is not >0?"—":Unit is ProgressUnit.Files or ProgressUnit.Scan?L.F($"{Speed:0.#} файлов/с"):
        Speed<1048576?L.F($"{Speed/1024:0.#} КиБ/с"):L.F($"{Speed/1048576:0.#} МиБ/с");
    internal string Remaining=>SecondsLeft is double secs?secs switch {
        <1=>L.S("Готово"),<60=>L.F($"≈ {Math.Ceiling(secs)} с"),<3600=>L.F($"≈ {Math.Ceiling(secs/60)} мин"),
        <86400=>L.F($"≈ {(int)(secs/3600)} ч {(int)(secs%3600/60)} мин"),
        _=>L.F($"≈ {Math.Ceiling(secs/86400)} дн.")}:"—";
}

// A bounded rolling window, using active time. The displayed network speed is over wire bytes.
// Time to completion follows logical work, including files checked again on resume.
internal sealed class RateWindow
{
    readonly Queue<(long Time,long Work,long Wire)> points=new();
    Meter? last;
    internal Meter Observe(Meter next,long now)
    {
        bool scan=next.Unit==ProgressUnit.Scan;
        if(scan)next=next with{Elapsed=now/1000d,Speed=null,SecondsLeft=null};
        if(next.Total<=0&&!scan||next.FileVerification.HasValue){last=null;points.Clear();return next;}
        if(last==null||next.Unit!=ProgressUnit.Patch&&next.Title!=last.Title||next.Total!=last.Total||next.Unit!=last.Unit||
           next.Network.HasValue!=last.Network.HasValue||next.Done<last.Done||next.Network<last.Network||
           scan&&next.Files<last.Files)
            points.Clear();
        last=next;
        while(points.Count>1 && now-points.Peek().Time>20000)points.Dequeue();
        long wire=scan?next.Files:next.Network??next.Done;
        points.Enqueue((now,next.Done,wire));
        while(points.Count>150)points.Dequeue();
        var start=points.Peek();
        double seconds=(now-start.Time)/1000d;
        if(seconds<1.5)return next;
        // A directory walk has no known total. Report completed entries per
        // second, never count the logical bytes of a file as data read.
        if(scan)return next with{Speed=(wire-start.Wire)/seconds};
        double rate=(next.Done-start.Work)/seconds;
        double? eta=rate>0&&next.Done<next.Total?(next.Total-next.Done)/rate:null;
        return next with {Speed=(wire-start.Wire)/seconds,SecondsLeft=eta};
    }
}
// Report bursts (one per completed file) should never queue thousands of UI
// callbacks. Job still samples every report and holds disk warnings until resume.
internal sealed class MeterDisplay(Action<Action> schedule,Action<Meter> display)
{
    Meter? pending;
    internal void Post(Meter value)
    {
        if(Interlocked.Exchange(ref pending,value)==null)schedule(Drain);
    }
    void Drain()
    {
        var value=Interlocked.Exchange(ref pending,null);
        if(value!=null)display(value);
    }
}

internal sealed class Job : IDisposable
{
    readonly CancellationTokenSource stop=new();
    readonly object gate=new();
    readonly Action<Meter> sink;
    readonly RateWindow samples=new();
    readonly Stopwatch running=Stopwatch.StartNew();
    long nextReport;
    TaskCompletionSource? paused;
    bool spaceHold;
    readonly LoadBudget? budget;
    readonly long started=Environment.TickCount64;
    // A manual pause cannot be converted into several workers' worth of burst credit.
    internal long BudgetClock{get{lock(gate)return started+running.ElapsedMilliseconds;}}
    internal long RateWait=>budget?.DelaySeconds(BudgetClock)??0;
    internal Job(Action<Meter> callback,int mb=0,int cpu=0)
    {
        sink=callback;
        if(mb>0||cpu>0)budget=new LoadBudget(mb,cpu);
    }
    internal ValueTask PaceAsync(long amount,CancellationToken worker=default)=>
        budget==null?default:budget.Pace(amount,this,worker);
    internal void Pace(long amount)
    {
        if(budget!=null)budget.Pace(amount,this,Token).AsTask().GetAwaiter().GetResult();
    }
    internal CancellationToken Token=>stop.Token;
    internal double ActiveSeconds { get { lock(gate) return running.Elapsed.TotalSeconds; } }
    internal bool IsPaused{get{lock(gate)return paused!=null;}}
    internal bool Due=>Environment.TickCount64>=Volatile.Read(ref nextReport);
    internal void Pause(bool state)
    {
        lock(gate) {
            if(state&&stop.IsCancellationRequested)return;
            if(state){running.Stop();paused??=new(TaskCreationOptions.RunContinuationsAsynchronously);}
            else{spaceHold=false;running.Start();paused?.TrySetResult();paused=null;}
        }
    }
    internal void Cancel(){stop.Cancel();Pause(false);}
    internal Task WaitAsync(CancellationToken worker=default)
    {
        Token.ThrowIfCancellationRequested();
        worker.ThrowIfCancellationRequested();
        lock(gate){Token.ThrowIfCancellationRequested();return paused?.Task.WaitAsync(worker.CanBeCanceled?worker:Token)??Task.CompletedTask;}
    }
    internal void Report(Meter meter,bool now=false)
    {
        lock(gate) {
            // Late progress from an in-flight worker must not hide the disk warning.
            if(spaceHold&&meter.MissingDisk==0)return;
            if(meter.MissingDisk>0){Token.ThrowIfCancellationRequested();Pause(true);spaceHold=true;}
            long time=Environment.TickCount64;
            if(!now && time<nextReport)return;
            Volatile.Write(ref nextReport,time+165);
            sink(samples.Observe(meter,running.ElapsedMilliseconds));
        }
    }
    public void Dispose(){Pause(false);stop.Dispose();}
}
internal record Safety(long Reserve,int Parallelism)
{
    internal bool Tune {get;init;}
    internal static Safety Standard=>new(Storage.Reserve,3){Tune=true};
    internal static Safety For(bool quiet)=>quiet?new(Storage.Reserve,1):Standard;
    internal int FileWorkers=>Parallelism==1?1:Math.Min(8,2*Parallelism);
    internal int DownloadWorkers=>Math.Min(8,2*Parallelism);
    internal void Check(string path,long bytes)=>Storage.RequireSpace(path,bytes,Reserve);
}
internal static class Hashing
{
    internal static bool CanReadPair(string root,long total)=>
        Environment.ProcessorCount>=4&&total>=(16L<<20)&&PackPlan.Detect(root)==DriveClass.Solid;
    internal static bool MatchesChunk(ReadOnlySpan<byte> bytes,ReadOnlySpan<byte> expected)
    {
        Span<byte> digest=stackalloc byte[SHA1.HashSizeInBytes];
        SHA1.HashData(bytes,digest);
        return digest.SequenceEqual(expected);
    }
    // One outstanding read while hashing the preceding block in order. No buffer
    // is returned to the pool until the OS has finished using it, even on cancel.
    internal static async ValueTask<byte[]> DownloadHash(FileStream file,long length,Job job,CancellationToken ct,Action<long> tick)
    {
        using var state=IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        var pool=System.Buffers.ArrayPool<byte>.Shared;
        var block=pool.Rent(1<<20);var next=pool.Rent(1<<20);
        try{
            int count=0;long read=0;
            while(read<length){
                await job.WaitAsync(ct);
                await job.PaceAsync(Math.Min(length-read,next.Length),ct);
                var pending=RandomAccess.ReadAsync(file.SafeFileHandle,next.AsMemory(0,(int)Math.Min(length-read,next.Length)),read,ct);
                int n;
                try{if(count>0)state.AppendData(block,0,count);}
                finally{n=await pending;}
                if(n==0)throw new EndOfStreamException();
                if(job.Due)tick(read);
                (block,next)=(next,block);count=n;read+=n;
            }
            ct.ThrowIfCancellationRequested();
            if(count>0)state.AppendData(block,0,count);
            return state.GetHashAndReset();
        }finally{pool.Return(block);pool.Return(next);}
    }
    internal static byte[] Hash(FileStream stream,HashAlgorithmName algorithm,CancellationToken cancel,IncrementalHash? additional=null)
    {
        using var state=IncrementalHash.CreateHash(algorithm);
        var buf=System.Buffers.ArrayPool<byte>.Shared.Rent(256*1024);
        try {
            stream.Position=0;
            int n;
            while((n=stream.Read(buf))>0){
                cancel.ThrowIfCancellationRequested();
                state.AppendData(buf,0,n);additional?.AppendData(buf,0,n);
            }
            return state.GetHashAndReset();
        }finally{System.Buffers.ArrayPool<byte>.Shared.Return(buf);}
    }
}
internal sealed record Claim(string Id,PackMode Mode);
/// <summary>Only files that this launcher actually owns can be unpacked. The log never supplies a filesystem path.</summary>
internal sealed class Journal : IDisposable
{
    private readonly FileStream stream;
    private readonly StreamWriter writer;
    readonly object gate=new();
    internal static Dictionary<string,Claim> Read(Library lib)=>ReadPath(lib.Journal);
    internal static Dictionary<string,Claim> ReadPath(string log,Dictionary<string,Claim>? unhelpful=null)
    {
        var result=new Dictionary<string,Claim>(StringComparer.OrdinalIgnoreCase);
        PathRules.CheckNoLinks(log);
        if(!File.Exists(log))return result;
        if(new FileInfo(log).Length>256L*1024*1024)throw new IOException(L.S("Слишком большой журнал сжатия."));
        using var s=new StreamReader(new FileStream(log,FileMode.Open,FileAccess.Read,FileShare.ReadWrite,1,FileOptions.SequentialScan),
            Encoding.UTF8,true,32768);
        // Stream the ledger with bounded line length. Retain only the path and
        // the stamp, including a final row without a terminating newline.
        var pool=System.Buffers.ArrayPool<char>.Shared;
        char[] buffer=pool.Rent(32768);
        const int maxRow=4096;
        int pending=0;
        bool oversize=false;
        try{
            while(true){
                int read=s.Read(buffer,pending,buffer.Length-pending);
                if(read==0){if(!oversize&&pending>0)Parse(buffer.AsSpan(0,pending));break;}
                var rest=buffer.AsSpan(0,pending+read);
                int end;
                while((end=rest.IndexOfAny('\r','\n'))>=0){
                    if(!oversize&&end is >0 and <=maxRow)Parse(rest[..end]);
                    oversize=false;
                    rest=rest[(end+1)..];
                }
                if(rest.Length>maxRow)oversize=true;
                pending=oversize?0:rest.Length;
                if(pending>0)rest.CopyTo(buffer);
            }
        }finally{pool.Return(buffer);}

        void Parse(ReadOnlySpan<char> row)
        {
            int first=row.IndexOf('\t');
            if(first<0)return;
            var op=row[..first];row=row[(first+1)..];
            int second=row.IndexOf('\t');
            if(second<0)return;
            var id=row[..second];var relative=row[(second+1)..];
            if(relative.Length>1600||relative.Contains('\t'))return;
            string name=relative.ToString();
            if(unhelpful is {Count:>0})unhelpful.Remove(name);
            if(op is "-"){
                result.Remove(name);
                // Only an explicit no-benefit marker may suppress another attempt.
                if(unhelpful!=null&&id.Length>2&&id[1]=='!'&&id[0] is >= '0' and <= '3')
                    unhelpful[name]=new(id[2..].ToString(),(PackMode)(id[0]-'0'));
            }else if(uint.TryParse(op,out uint m)&&m<4)result[name]=new(id.ToString(),(PackMode)m);
        }
        return result;
    }
    internal Journal(Library lib):this(lib.Journal){}
    internal Journal(string log)
    {
        PathRules.CheckNoLinks(log);
        Directory.CreateDirectory(Path.GetDirectoryName(log)!);
        stream=new FileStream(log,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.Read);
        try{
            Storage.EnsureLocation(stream.SafeFileHandle,log);
            stream.Seek(0,SeekOrigin.End);
            writer=new StreamWriter(stream,new UTF8Encoding(false),4096,true){AutoFlush=true};
            writer.WriteLine();
        }catch{stream.Dispose();throw;}
    }
    internal void Set(string relative,FileIdentity id,PackMode? mode)
    {
        lock(gate)writer.WriteLine($"{(mode.HasValue?((uint)mode.Value).ToString(CultureInfo.InvariantCulture):"-")}\t{id.Stamp}\t{relative}");
    }
    internal void NoSavings(string path,FileIdentity id,PackMode algorithm)
    {
        lock(gate)writer.WriteLine($"-\t{(uint)algorithm}!{id.Stamp}\t{path}");
    }
    public void Dispose(){lock(gate){writer.Dispose();stream.Dispose();}}
}
internal record Packed(bool Changed,long Saved,PackMode? Result);
internal static class SingleFile
{
    internal const long Padding=8L<<20;
    internal static FileStream OpenStable(string path)=>OpenStable(path,out _);
    internal static FileStream OpenStable(string path,out FileIdentity id,bool repeated=false,bool asynchronous=false)
    {
        var options=repeated?FileOptions.None:FileOptions.SequentialScan;
        if(asynchronous)options|=FileOptions.Asynchronous;
        var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,repeated||asynchronous?1:131072,options);
        try{id=Storage.EnsureLocation(file.SafeFileHandle,path);return file;}
        catch{file.Dispose();throw;}
    }
    internal static Packed Apply(string path,string relative,PackMode mode,bool restore,Journal journal,Claim? claim,
        Safety limits,int cluster,CancellationToken token,byte[]? steamHash=null,bool libraryAsset=false,long? expectedSize=null,AsaWrite? asa=null)
    {
        var info=new FileInfo(path);
        if(expectedSize.HasValue&&info.Length!=expectedSize.Value)throw new IOException(L.S("Файл изменился. Повтори анализ."));
        if(!(asa!=null?asa.Accept(path,relative,info.Length):libraryAsset?OtherGames.Eligible(relative,info.Length):PathRules.Eligible(relative,info.Length)))throw new InvalidDataException(L.S("Недопустимый файл для сжатия."));
        if((info.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Encrypted|FileAttributes.Compressed|FileAttributes.ReadOnly))!=0
            ||info.Attributes.HasFlag(FileAttributes.SparseFile)&&(asa==null||Storage.Allocated(path)<info.Length))
            return new(false,0,null);
        mode=SmartPack.For(mode,relative,info.Length);
        // Reading the file again during WOF and integrity verification benefits from the cache.
        using var file=OpenStable(path,out var id,info.Length<=256L*1024*1024);
        if(id.Size!=info.Length)throw new IOException(L.S("Файл изменился. Повтори анализ."));
        var handle=file.SafeFileHandle;
        var old=Storage.Mode(handle,path);
        var before=Storage.Round(Storage.Allocated(handle,path),cluster);
        if(restore) {
            if(old==null || claim==null || claim.Id!=id.Stamp||old!=claim.Mode)return new(false,0,old);
        }else if(old!=null)return new(false,0,old);
        limits.Check(path,id.Size+Padding);
        var alg=steamHash==null?HashAlgorithmName.SHA256:HashAlgorithmName.SHA1;
        var digest=asa!=null?asa.BeforeChange(file,id,restore,token,steamHash):steamHash??Hashing.Hash(file,alg,token);
        token.ThrowIfCancellationRequested();
        if(restore) {
            Storage.Restore(file.SafeFileHandle);
        } else {
            journal.Set(relative,id,mode);
            if(!Storage.Pack(file.SafeFileHandle,mode)) {
                if(libraryAsset)journal.Set(relative,id,null);
                else journal.NoSavings(relative,Storage.Identify(file.SafeFileHandle),mode);
                return new(false,0,null);
            }
        }
        var after=Storage.Round(Storage.Allocated(handle,path),cluster);
        var actual=Storage.Mode(handle,path);
        bool reverted=!restore&&actual.HasValue&&after>=before;
        if(reverted){
            Storage.Restore(file.SafeFileHandle);
            actual=Storage.Mode(handle,path);after=Storage.Round(Storage.Allocated(handle,path),cluster);
        }
        // Do not interrupt a file between a transform and its integrity check.
        var check=Hashing.Hash(file,alg,CancellationToken.None);
        if(!digest.AsSpan().SequenceEqual(check))
            throw new InvalidDataException(L.S("Контрольная сумма не совпала. Выполни проверку файлов ARK в Steam."));
        if(restore && actual!=null)throw new IOException(L.S("Windows не сняла сжатие."));
        if(reverted&&!libraryAsset&&actual==null)journal.NoSavings(relative,Storage.Identify(file.SafeFileHandle),mode);
        else if(restore||actual==null)journal.Set(relative,id,null);
        else if(asa!=null)journal.Set(relative,Storage.Identify(file.SafeFileHandle),actual);
        return new(actual!=old,before-after,actual);
    }
}
