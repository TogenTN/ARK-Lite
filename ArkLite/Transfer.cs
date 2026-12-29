using System.Buffers;
using System.Collections.Concurrent;
using SteamKit2;
namespace ArkLite;

internal delegate Task<int> FetchBlock(uint depot,DepotManifest.ChunkData chunk,byte[] buffer,CancellationToken token);
internal sealed record TransferResult(Outcome Outcome,Dictionary<string,FileIdentity> Receipts);

/// <summary>Bounds temporary space by processing large files one at a time. The final path is never a partial download.</summary>
internal sealed class Transfer(Library lib,TransferPlan plan,Job job,Safety limits,FetchBlock fetch,
    Action? checkResume=null,Func<long>? readFree=null,ulong owner=0)
{
    AsaPartial? stagedFiles;
    readonly ConcurrentDictionary<string,FileIdentity> receipts=new(StringComparer.OrdinalIgnoreCase);
    readonly int cluster=Storage.Cluster(lib.Root);
    readonly long total=plan.Logical;
    long processed,actual,packed,net;
    int changed,completed;
    readonly string title=L.S("Получаю файлы")+" · "+(plan.Selection.Ascended?"Ascended":"Evolved");
    Task? packing;
    long sparseSaved;
    long Free()=>readFree?.Invoke()??Storage.Free(lib.Root);
    internal static long Scratch(Payload file,bool asa)=>asa&&AsaWrite.Large(file.Name,file.Length)?Math.Min(file.Length,128L<<20):file.Length;
    static bool Packable(Payload f,bool asa)=>asa?AsaWrite.Small(f.Name,f.Length):PathRules.Eligible(f.Name,f.Length);
    internal static long Peak(Payload f,bool asa,long prior=0)
    {
        long incoming=Math.Min(Math.Max(0,f.Length-prior),Scratch(f,asa));
        return checked(incoming+(Packable(f,asa)?f.Length+SingleFile.Padding:4L<<20));
    }
    // Bound the whole small-file batch, including temporary compression buffers.
    // Near the reserve we admit a single file and recheck before the next one.
    internal static int Batch(Payload[] files,int first,bool asa,long available,int workers)
    {
        int end=Math.Min(files.Length,first+256);
        if(workers==1)return 1;
        long working=0,write=0;
        for(int i=first;i<end;i++){
            var item=files[i];
            write+=item.Length;
            working=Math.Max(working,Peak(item,asa)-item.Length);
            if(write+working*Math.Min(workers,i-first+1)>available)return Math.Max(1,i-first);
        }
        return end-first;
    }
    async ValueTask RoomAsync(long bytes,CancellationToken ct)
    {
        bool waited=false;
        while(true){
            await job.WaitAsync(ct);
            long free=Free(),gap=checked(bytes+limits.Reserve)-free;
            if(gap<=0)break;
            job.Report(new(title,DiskRoom.Low(lib.Short,gap)+" "+L.F($"В расчёт включён резерв {Catalog.SimpleSize(limits.Reserve)}."),
                Interlocked.Read(ref processed),total,Interlocked.Read(ref packed)+Interlocked.Read(ref sparseSaved),
                Volatile.Read(ref completed),Network:Interlocked.Read(ref net),FreeDisk:free,MissingDisk:gap),true);
            waited=true;
        }
        if(waited){
            ct.ThrowIfCancellationRequested();
            checkResume?.Invoke();
            job.Report(new(title,L.S("Подготовка загрузки"),Interlocked.Read(ref processed),total,
                Interlocked.Read(ref packed),Volatile.Read(ref completed),Network:Interlocked.Read(ref net),FreeDisk:Free()),true);
        }
    }
    bool CanOverlap(Payload file,Payload next)
    {
        bool asa=plan.Selection.Ascended;
        return limits.Parallelism>1&&Packable(file,asa)&&Free()>=limits.Reserve+file.Length+Peak(next,asa)+(64L<<20);
    }
    internal async Task<TransferResult> RunAsync()
    {
        job.Token.ThrowIfCancellationRequested();
        await RoomAsync(64L<<20,job.Token);
        using var tracking=lib.IsAsa&&owner!=0?new AsaPartial(lib,plan,owner,job,checkResume):null;
        stagedFiles=tracking;
        if(tracking==null)TransferRecord.Begin(lib,plan);
        foreach(string dir in plan.Dirs){
            job.Token.ThrowIfCancellationRequested();
            var full=PathRules.FileUnder(lib.Stage,dir);
            PathRules.CheckNoLinks(full);
            Directory.CreateDirectory(full);
        }
        using var log=new Journal(lib);
        job.Report(new(title,L.S("Подготовка загрузки"),0,total,Network:0,FreeDisk:Free()),true);
        int n=0;
        // Back-pressure: one verified file may be packing while we fetch the next. Never build up a second copy of the game.
        using var pipe=CancellationTokenSource.CreateLinkedTokenSource(job.Token);
        try{
            while(n<plan.Files.Length && plan.Files[n].Length>LargeFile){
                var item=plan.Files[n++];
                await DownloadFile(item,log,limits.DownloadWorkers,pipe.Token,pipe,n<plan.Files.Length?plan.Files[n]:null);
            }
        }finally{
            if(packing!=null)await packing;
        }
        var options=new ParallelOptions{CancellationToken=job.Token,MaxDegreeOfParallelism=limits.FileWorkers};
        while(n<plan.Files.Length){
            await job.WaitAsync();
            int count=Batch(plan.Files,n,plan.Selection.Ascended,Free()-limits.Reserve,limits.FileWorkers);
            if(count==1)await DownloadFile(plan.Files[n],log,1,job.Token);
            else await Parallel.ForEachAsync(Enumerable.Range(n,count),options,
                async(i,ct)=>await DownloadFile(plan.Files[i],log,1,ct));
            n+=count;
        }
        if(receipts.Count!=plan.Files.Length||processed!=total)throw new IOException(L.S("Не все файлы прошли проверку."));
        job.Report(new(L.S("Файлы проверены"),L.S("Загрузка завершена"),total,total,packed,receipts.Count),true);
        return new(new(changed,0,packed,actual),new(receipts,StringComparer.OrdinalIgnoreCase));
    }
    void Increment(long size,Payload file,long transfer=0)
    {
        long ready=Interlocked.Add(ref processed,size);
        long online=Interlocked.Add(ref net,transfer);
        if(job.Due)job.Report(new(title,Path.GetFileName(file.Name),
            ready,total,Interlocked.Read(ref packed)+Interlocked.Read(ref sparseSaved),Volatile.Read(ref completed),Network:online,FreeDisk:Free()));
    }
    const long LargeFile=32L<<20;
    async ValueTask<bool> Matches(FileStream stream,Payload file,CancellationToken token,bool existing)
    {
        if(stream.Length!=file.Length)return false;
        if(file.Length==0 && file.Digest.All(b=>b==0))return true;
        if(file.Length<=LargeFile)return Hashing.Hash(stream,HashAlgorithmName.SHA1,token).AsSpan().SequenceEqual(file.Digest);
        // Large packages are handled one at a time. Downloaded bytes are already
        // credited. A resumed file earns its credit only once, as we inspect it.
        void Checking(long bytes){
            job.Report(new(L.S("Сверяю с данными Steam"),Path.GetFileName(file.Name),Interlocked.Read(ref processed)+(existing?bytes:0),total,
                Interlocked.Read(ref packed)+Interlocked.Read(ref sparseSaved),Volatile.Read(ref completed),
                Network:Interlocked.Read(ref net),FreeDisk:Free(),Elapsed:job.ActiveSeconds){
                FileVerification=(double)bytes/file.Length
            });
        }
        var digest=await Hashing.DownloadHash(stream,file.Length,job,token,Checking);
        return stream.Length==file.Length&&digest.AsSpan().SequenceEqual(file.Digest);
    }
    static void ValidateBlock(ReadOnlySpan<byte> data,DepotManifest.ChunkData block)
    {
        if(data.Length!=block.UncompressedLength || !Hashing.MatchesChunk(data,block.ChunkID))
            throw new InvalidDataException(L.S("Контрольная сумма блока Steam не совпала. Возобнови загрузку."));
    }
    async Task DownloadFile(Payload file,Journal log,int width,CancellationToken ct,CancellationTokenSource? pipe=null,Payload? next=null)
    {
        await job.WaitAsync(ct);
        bool large=plan.Selection.Ascended&&AsaWrite.Large(file.Name,file.Length);
        var output=PathRules.FileUnder(lib.Stage,file.Name);
        var directory=Path.GetDirectoryName(output)!;
        PathRules.CheckNoLinks(directory);Directory.CreateDirectory(directory);
        PathRules.CheckNoLinks(output);
        string part=Path.Combine(lib.Parts,AsaPartial.PartialName(file.Name,Convert.ToHexString(file.Digest)));
        PathRules.CheckNoLinks(part);
        bool ready=File.Exists(output);
        if(ready){
            using var stable=SingleFile.OpenStable(output,out _,asynchronous:file.Length>LargeFile);
            if(!await Matches(stable,file,ct,true))
                throw new InvalidDataException(L.S("Готовый файл изменён. Перемести его из временной папки и повтори загрузку. Файл — ")+file.Name);
            Increment(file.Length,file);
        }else{
            bool resume=File.Exists(part);
            long prior=resume?new FileInfo(part).Length:0;
            if(prior>file.Length)throw new InvalidDataException(L.S("Неверный размер временного файла."));
            bool alreadyPacked=resume && Storage.Mode(part).HasValue;
            if(alreadyPacked){
                using var check=SingleFile.OpenStable(part,out _,asynchronous:file.Length>LargeFile);
                if(!await Matches(check,file,ct,true))throw new InvalidDataException(L.S("Содержимое временного файла изменилось."));
                Increment(file.Length,file);
            }else{
                await RoomAsync(Peak(file,plan.Selection.Ascended,prior),ct);
                bool sparse=false;
                if(large){
                    sparse=resume?File.GetAttributes(part).HasFlag(FileAttributes.SparseFile):SparseStream.Create(part);
                    resume=true;
                    if(!sparse)await RoomAsync(file.Length-prior+(4L<<20),ct);
                }
                long downloaded=0;
                using var stream=new FileStream(part,resume?FileMode.Open:FileMode.CreateNew,FileAccess.ReadWrite,FileShare.Read,1,
                    FileOptions.Asynchronous|FileOptions.RandomAccess);
                var observed=Storage.EnsureLocation(stream.SafeFileHandle,part);
                stagedFiles?.See(file,observed);
                if(stream.Length!=prior)throw new InvalidDataException(L.S("Временный файл был изменён."));
                // Existing chunks are independently checked, including gaps left after stopping parallel writes.
                async ValueTask GetPart(DepotManifest.ChunkData chunk,CancellationToken cancel)
                {
                    await job.WaitAsync(cancel);
                    int count=checked((int)chunk.UncompressedLength);
                    await job.PaceAsync(count,cancel);
                    long offset=checked((long)chunk.Offset);
                    byte[] buffer=ArrayPool<byte>.Shared.Rent(count);
                    try {
                        if(offset+count<=prior){
                            int len=await RandomAccess.ReadAsync(stream.SafeFileHandle,buffer.AsMemory(0,count),offset,cancel);
                            if(len==count && Hashing.MatchesChunk(buffer.AsSpan(0,len),chunk.ChunkID)){
                                Increment(count,file);return;
                            }
                        }
                        if(large){
                            long end=Interlocked.Add(ref downloaded,count);
                            if(end==count||(end>>26)!=((end-count)>>26))await RoomAsync(128L<<20,cancel);
                        }
                        int received=await fetch(file.Depot,chunk,buffer,cancel);
                        if(received!=count)throw new InvalidDataException(L.S("Steam вернул неполный блок."));
                        ValidateBlock(buffer.AsSpan(0,received),chunk);
                        cancel.ThrowIfCancellationRequested();
                        if(sparse){
                            long holes=await SparseStream.WriteAsync(stream.SafeFileHandle,buffer.AsMemory(0,count),offset,prior,cancel);
                            Interlocked.Add(ref sparseSaved,holes);
                        }else await RandomAccess.WriteAsync(stream.SafeFileHandle,buffer.AsMemory(0,count),offset,cancel);
                        Increment(count,file,chunk.CompressedLength);
                    }finally{ArrayPool<byte>.Shared.Return(buffer);}
                }
                if(width==1 || file.Chunks.Length<=1)foreach(var chunk in file.Chunks)await GetPart(chunk,ct);
                else await Parallel.ForEachAsync(file.Chunks,new ParallelOptions{CancellationToken=ct,MaxDegreeOfParallelism=width},GetPart);
                if(sparse&&stream.Length<file.Length)stream.SetLength(file.Length);
                await stream.FlushAsync(ct);
                if(!await Matches(stream,file,ct,false))throw new InvalidDataException(L.S("Ошибка проверки загрузки файла ")+Path.GetFileName(file.Name));
            }
        }
        await job.WaitAsync(ct);
        if(pipe!=null&&packing!=null){await packing;packing=null;}
        if(Packable(file,plan.Selection.Ascended)&&!Storage.Mode(ready?output:part).HasValue)
            await RoomAsync(file.Length+SingleFile.Padding,ct);
        void Finish()
        {
            try{Commit(file,log,ct,ready,output,part);}
            catch{pipe?.Cancel();throw;}
        }
        if(pipe!=null&&next!=null&&CanOverlap(file,next))packing=Task.Run(Finish);
        else Finish();
    }
    void Commit(Payload file,Journal log,CancellationToken ct,bool ready,string output,string part)
    {
        job.WaitAsync(ct).GetAwaiter().GetResult();
        var current=ready?output:part;
        bool asa=plan.Selection.Ascended;
        if((asa?AsaWrite.Small(file.Name,file.Length):PathRules.Eligible(file.Name,file.Length))&&!Storage.Mode(current).HasValue){
            if(file.Length>LargeFile)job.Report(new(L.S("Сжимаю файл"),Path.GetFileName(file.Name),
                Interlocked.Read(ref processed),total,Interlocked.Read(ref packed),Volatile.Read(ref completed),Network:Interlocked.Read(ref net),FreeDisk:Free()),true);
            AsaWrite? guard=asa?new(current,new(Path.GetFileName(file.Name),file.Length,file.Digest),null,null):null;
            SingleFile.Apply(current,file.Name,plan.Selection.Mode,false,log,null,limits,cluster,ct,file.Digest,expectedSize:file.Length,asa:guard);
        }
        if(!ready)File.Move(part,output,false);
        using var final=SingleFile.OpenStable(output,out var stamp,true);
        if(stamp.Size!=file.Length)throw new IOException(L.S("Размер сохранённого файла изменился."));
        stagedFiles?.See(file,stamp);
        receipts[file.Name]=stamp;Interlocked.Increment(ref completed);
        long disk=Storage.Round(Storage.Allocated(final.SafeFileHandle,output),cluster);
        long delta=Math.Max(0,Storage.Round(file.Length,cluster)-disk);
        if(asa&&AsaWrite.Large(file.Name,file.Length)){
            Interlocked.Exchange(ref sparseSaved,0);
            if(delta>0&&File.GetAttributes(output).HasFlag(FileAttributes.SparseFile)){
                using var sparseLog=new Journal(Path.Combine(lib.Work,"sparse-v1.tsv"));
                sparseLog.Set(file.Name,stamp,PackMode.Fast);
            }
        }
        if(delta>0)Interlocked.Increment(ref changed);
        Interlocked.Add(ref packed,delta);Interlocked.Add(ref actual,disk);
    }
}
