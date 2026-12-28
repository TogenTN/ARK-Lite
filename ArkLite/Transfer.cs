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
    readonly string title=L.S("Загрузка и сжатие · ")+plan.Selection.Mode.Algo();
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
        while(n<plan.Files.Length && plan.Files[n].Length>32L*1024*1024){
            await DownloadFile(plan.Files[n++],log,limits.DownloadWorkers,job.Token);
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
            ready,total,Interlocked.Read(ref packed),Volatile.Read(ref completed),Network:online));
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
    async Task DownloadFile(Payload file,Journal log,int width,CancellationToken ct)
    {
        await job.WaitAsync(ct);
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
            limits.Check(lib.Root,file.Length-prior+headroom+(4L<<20));
            bool alreadyPacked=resume && Storage.Mode(part).HasValue;
            if(alreadyPacked){
                using var check=SingleFile.OpenStable(part);
                if(!Matches(check,file,ct))throw new InvalidDataException(L.S("Содержимое временного файла изменилось."));
                Increment(file.Length,file);
            }else{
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
                        int received=await fetch(file.Depot,chunk,buffer,cancel);
                        if(received!=count)throw new InvalidDataException(L.S("Steam вернул неполный блок."));
                        ValidateBlock(buffer.AsSpan(0,received),chunk);
                        cancel.ThrowIfCancellationRequested();
                        await RandomAccess.WriteAsync(stream.SafeFileHandle,buffer.AsMemory(0,count),offset,cancel);
                        Increment(count,file,chunk.CompressedLength);
                    }finally{ArrayPool<byte>.Shared.Return(buffer);}
                }
                if(width==1 || file.Chunks.Length<=1)foreach(var chunk in file.Chunks)await GetPart(chunk,ct);
                else await Parallel.ForEachAsync(file.Chunks,new ParallelOptions{CancellationToken=ct,MaxDegreeOfParallelism=width},GetPart);
                await stream.FlushAsync(ct);
                if(!Matches(stream,file,ct))throw new InvalidDataException(L.S("Ошибка проверки загрузки файла ")+Path.GetFileName(file.Name));
            }
        }
        await job.WaitAsync(ct);
        var current=ready?output:part;
        if(PathRules.Eligible(file.Name,file.Length) && !Storage.Mode(current).HasValue)
            SingleFile.Apply(current,file.Name,plan.Selection.Mode,false,log,null,limits,cluster,ct,file.Digest);
        if(!ready)File.Move(part,output,false);
        using var final=SingleFile.OpenStable(output);
        var stamp=Storage.Identify(final.SafeFileHandle);
        if(stamp.Size!=file.Length)throw new IOException(L.S("Размер сохранённого файла изменился."));
        receipts[file.Name]=stamp;Interlocked.Increment(ref completed);
        long disk=Storage.Round(Storage.Allocated(output),cluster);
        long delta=Math.Max(0,Storage.Round(file.Length,cluster)-disk);
        if(delta>0)Interlocked.Increment(ref changed);
        Interlocked.Add(ref packed,delta);Interlocked.Add(ref actual,disk);
    }
}
