namespace ArkLite;

internal enum ProgressUnit { Bytes, Files, Scan, Seconds }
internal record Meter(string Title,string Detail,long Done=0,long Total=0,long Saved=0,int Files=0,
    ProgressUnit Unit=ProgressUnit.Bytes,long? Network=null,double? Speed=null,double? SecondsLeft=null,long Prior=0,long SampleRam=0)
{
    internal double Ratio=>Total<=0?0:Math.Clamp((double)Done/Total,0,1);
    internal string SpeedLabel=>Speed is not >0?"—":Unit==ProgressUnit.Files?L.F($"{Speed:0.#} файлов/с"):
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
        if(next.Total<=0||next.Unit==ProgressUnit.Scan) {last=null;points.Clear();return next;}
        if(last==null||next.Title!=last.Title||next.Total!=last.Total||next.Unit!=last.Unit||
           next.Network.HasValue!=last.Network.HasValue||next.Done<last.Done||next.Network<last.Network)
            points.Clear();
        last=next;
        while(points.Count>1 && now-points.Peek().Time>20000)points.Dequeue();
        long wire=next.Network??next.Done;
        points.Enqueue((now,next.Done,wire));
        while(points.Count>150)points.Dequeue();
        var start=points.Peek();
        double seconds=(now-start.Time)/1000d;
        if(seconds<1.5)return next;
        double rate=(next.Done-start.Work)/seconds;
        double? eta=rate>0&&next.Done<next.Total?(next.Total-next.Done)/rate:null;
        return next with {Speed=(wire-start.Wire)/seconds,SecondsLeft=eta};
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
    internal Job(Action<Meter> callback){sink=callback;}
    internal CancellationToken Token=>stop.Token;
    internal double ActiveSeconds { get { lock(gate) return running.Elapsed.TotalSeconds; } }
    internal bool IsPaused{get{lock(gate)return paused!=null;}}
    internal bool Due=>Environment.TickCount64>=Volatile.Read(ref nextReport);
    internal void Pause(bool state)
    {
        lock(gate) {
            if(state&&stop.IsCancellationRequested)return;
            if(state){running.Stop();paused??=new(TaskCreationOptions.RunContinuationsAsynchronously);}
            else{running.Start();paused?.TrySetResult();paused=null;}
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
    internal static byte[] Hash(FileStream stream,HashAlgorithmName algorithm,CancellationToken cancel)
    {
        using var state=IncrementalHash.CreateHash(algorithm);
        var buf=System.Buffers.ArrayPool<byte>.Shared.Rent(256*1024);
        try {
            stream.Position=0;
            int n;
            while((n=stream.Read(buf))>0){cancel.ThrowIfCancellationRequested();state.AppendData(buf,0,n);}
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
        using var s=new StreamReader(new FileStream(log,FileMode.Open,FileAccess.Read,FileShare.ReadWrite),Encoding.UTF8);
        while(s.ReadLine() is string row){
            string[] fields=row.Split('\t');
            if(fields.Length!=3 || fields[2].Length>1600)continue;
            unhelpful?.Remove(fields[2]);
            if(fields[0]=="-"){
                result.Remove(fields[2]);
                // 2.0 treats this as a normal removal. Only explicit 2.1 markers
                // can skip another attempt. A manual restore must never do so.
                if(unhelpful!=null&&fields[1].Length>2&&fields[1][1]=='!'&&fields[1][0] is >= '0' and <= '3')
                    unhelpful[fields[2]]=new(fields[1][2..],(PackMode)(fields[1][0]-'0'));
                continue;
            }
            if(uint.TryParse(fields[0],out uint m) && m<4)result[fields[2]]=new(fields[1],(PackMode)m);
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
    internal static FileStream OpenStable(string path)=>OpenStable(path,out _);
    internal static FileStream OpenStable(string path,out FileIdentity id,bool repeated=false)
    {
        var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,repeated?1:131072,
            repeated?FileOptions.None:FileOptions.SequentialScan);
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
        var old=Storage.Mode(path);
        var before=Storage.Round(Storage.Allocated(path),cluster);
        if(restore) {
            if(old==null || claim==null || claim.Id!=id.Stamp||old!=claim.Mode)return new(false,0,old);
        }else if(old!=null)return new(false,0,old);
        limits.Check(path,id.Size+8L*1024*1024);
        var alg=steamHash==null?HashAlgorithmName.SHA256:HashAlgorithmName.SHA1;
        var digest=steamHash??Hashing.Hash(file,alg,token);
        asa?.Validate(file,id,restore,token);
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
        var after=Storage.Round(Storage.Allocated(path),cluster);
        var actual=Storage.Mode(path);
        bool reverted=!restore&&actual.HasValue&&after>=before;
        if(reverted){
            Storage.Restore(file.SafeFileHandle);
            actual=Storage.Mode(path);after=Storage.Round(Storage.Allocated(path),cluster);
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
