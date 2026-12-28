using System.Buffers;
using System.Collections.Concurrent;
using SteamKit2;
namespace ArkLite;

internal delegate Task<int> FetchBlock(uint depot,DepotManifest.ChunkData chunk,byte[] buffer,CancellationToken token);
internal sealed record TransferResult(Outcome Outcome,Dictionary<string,FileIdentity> Receipts);

/// <summary>Bounds temporary space by processing large files one at a time. The final path is never a partial download.</summary>
internal sealed class Transfer(Library lib,TransferPlan plan,Job job,Safety limits,FetchBlock fetch)
{
    readonly ConcurrentDictionary<string,FileIdentity> receipts=new(StringComparer.OrdinalIgnoreCase);
    readonly int cluster=Storage.Cluster(lib.Root);
    readonly long total=plan.Logical;
    long processed,actual,packed,net;
    int changed,completed;
    readonly string title=L.S("Загрузка и сжатие · ")+(plan.Selection.Ascended?"Ascended":plan.Selection.Mode.Label());
    Task? packing;
    long sparseSaved;
    internal static long Scratch(Payload file,bool asa)=>asa&&AsaWrite.Large(file.Name,file.Length)?Math.Min(file.Length,128L<<20):file.Length;
    bool CanOverlap(Payload file,Payload next)
    {
        bool canPack=plan.Selection.Ascended?AsaWrite.Small(file.Name,file.Length):PathRules.Eligible(file.Name,file.Length);
        return limits.Parallelism>1&&canPack&&lib.Free>=limits.Reserve+file.Length+Scratch(next,plan.Selection.Ascended)+(64L<<20);
    }
    internal async Task<TransferResult> RunAsync()
    {
        job.Token.ThrowIfCancellationRequested();
        limits.Check(lib.Root,64L<<20);
        TransferRecord.Begin(lib,plan);
        foreach(string dir in plan.Dirs){
            job.Token.ThrowIfCancellationRequested();
            var full=PathRules.FileUnder(lib.Stage,dir);
            PathRules.CheckNoLinks(full);
            Directory.CreateDirectory(full);
        }
        using var log=new Journal(lib);
        job.Report(new(title,L.S("Подготовка загрузки"),0,total,Network:0),true);
        int n=0;
        // Back-pressure: one verified file may be packing while we fetch the next. Never build up a second copy of the game.
        using var pipe=CancellationTokenSource.CreateLinkedTokenSource(job.Token);
        try{
            while(n<plan.Files.Length && plan.Files[n].Length>32L*1024*1024){
                var item=plan.Files[n++];
                await DownloadFile(item,log,limits.DownloadWorkers,pipe.Token,pipe,n<plan.Files.Length?plan.Files[n]:null);
            }
        }finally{
            if(packing!=null)await packing;
        }
        await Parallel.ForEachAsync(plan.Files.Skip(n),
            new ParallelOptions{CancellationToken=job.Token,MaxDegreeOfParallelism=limits.FileWorkers},
            async(f,ct)=>await DownloadFile(f,log,1,ct));
        if(receipts.Count!=plan.Files.Length||processed!=total)throw new IOException(L.S("Не все файлы прошли проверку."));
        job.Report(new(L.S("Файлы проверены"),L.S("Загрузка завершена"),total,total,packed,receipts.Count),true);
        return new(new(changed,0,packed,actual),new(receipts,StringComparer.OrdinalIgnoreCase));
    }
    void Increment(long size,Payload file,long transfer=0)
    {
        long ready=Interlocked.Add(ref processed,size);
        long online=Interlocked.Add(ref net,transfer);
        if(job.Due)job.Report(new(title,Path.GetFileName(file.Name),
            ready,total,Interlocked.Read(ref packed)+Interlocked.Read(ref sparseSaved),Volatile.Read(ref completed),Network:online));
    }
    static bool Matches(FileStream stream,Payload file,CancellationToken token)
    {
        if(stream.Length!=file.Length)return false;
        if(file.Length==0 && file.Digest.All(b=>b==0))return true;
        return Hashing.Hash(stream,HashAlgorithmName.SHA1,token).AsSpan().SequenceEqual(file.Digest);
    }
    static void ValidateBlock(ReadOnlySpan<byte> data,DepotManifest.ChunkData block)
    {
        if(data.Length!=block.UncompressedLength || !SHA1.HashData(data).AsSpan().SequenceEqual(block.ChunkID!))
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
        string tag=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(file.Name+":"+Convert.ToHexString(file.Digest))));
        string part=Path.Combine(lib.Parts,tag+".part");
        PathRules.CheckNoLinks(part);
        bool ready=File.Exists(output);
        if(ready){
            using var stable=SingleFile.OpenStable(output);
            if(!Matches(stable,file,ct))
                throw new InvalidDataException(L.S("Готовый файл изменён. Перемести его из временной папки и повтори загрузку. Файл — ")+file.Name);
            Increment(file.Length,file);
        }else{
            bool resume=File.Exists(part);
            long prior=resume?new FileInfo(part).Length:0;
            if(prior>file.Length)throw new InvalidDataException(L.S("Неверный размер временного файла."));
            long headroom=width==1 ? (limits.FileWorkers-1L)*(32L<<20):0;
            limits.Check(lib.Root,Math.Min(file.Length-prior,Scratch(file,plan.Selection.Ascended))+headroom+(4L<<20));
            bool alreadyPacked=resume && Storage.Mode(part).HasValue;
            if(alreadyPacked){
                using var check=SingleFile.OpenStable(part);
                if(!Matches(check,file,ct))throw new InvalidDataException(L.S("Содержимое временного файла изменилось."));
                Increment(file.Length,file);
            }else{
                bool sparse=false;
                if(large){
                    sparse=resume?File.GetAttributes(part).HasFlag(FileAttributes.SparseFile):SparseStream.Create(part);
                    resume=true;
                    if(!sparse)limits.Check(lib.Root,file.Length-prior+(4L<<20));
                }
                long downloaded=0;
                using var stream=new FileStream(part,resume?FileMode.Open:FileMode.CreateNew,FileAccess.ReadWrite,FileShare.Read,1,
                    FileOptions.Asynchronous|FileOptions.RandomAccess);
                Storage.EnsureLocation(stream.SafeFileHandle,part);
                if(stream.Length!=prior)throw new InvalidDataException(L.S("Временный файл был изменён."));
                // Existing chunks are independently checked, including gaps left after stopping parallel writes.
                async ValueTask GetPart(DepotManifest.ChunkData chunk,CancellationToken cancel)
                {
                    await job.WaitAsync(cancel);
                    int count=checked((int)chunk.UncompressedLength);
                    long offset=checked((long)chunk.Offset);
                    byte[] buffer=ArrayPool<byte>.Shared.Rent(count);
                    try {
                        if(offset+count<=prior){
                            int len=await RandomAccess.ReadAsync(stream.SafeFileHandle,buffer.AsMemory(0,count),offset,cancel);
                            if(len==count && SHA1.HashData(buffer.AsSpan(0,len)).AsSpan().SequenceEqual(chunk.ChunkID!)){
                                Increment(count,file);return;
                            }
                        }
                        if(large){
                            long end=Interlocked.Add(ref downloaded,count);
                            if((end>>26)!=((end-count)>>26))limits.Check(lib.Root,128L<<20);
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
                if(!Matches(stream,file,ct))throw new InvalidDataException(L.S("Ошибка проверки загрузки файла ")+Path.GetFileName(file.Name));
            }
        }
        await job.WaitAsync(ct);
        if(pipe!=null&&packing!=null){await packing;packing=null;}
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
            if(file.Length>(32L<<20))job.Report(new(title,L.S("Сжатие")+" · "+Path.GetFileName(file.Name),
                Interlocked.Read(ref processed),total,Interlocked.Read(ref packed),Volatile.Read(ref completed),Network:Interlocked.Read(ref net)),true);
            AsaWrite? guard=asa?new(current,new(Path.GetFileName(file.Name),file.Length,file.Digest),null,null):null;
            SingleFile.Apply(current,file.Name,plan.Selection.Mode,false,log,null,limits,cluster,ct,file.Digest,expectedSize:file.Length,asa:guard);
        }
        if(!ready)File.Move(part,output,false);
        using var final=SingleFile.OpenStable(output);
        var stamp=Storage.Identify(final.SafeFileHandle);
        if(stamp.Size!=file.Length)throw new IOException(L.S("Размер сохранённого файла изменился."));
        receipts[file.Name]=stamp;Interlocked.Increment(ref completed);
        long disk=Storage.Round(Storage.Allocated(output),cluster);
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
