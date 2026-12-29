using SteamKit2;
using System.Buffers;
namespace ArkLite.Delta;

internal static class PatchChunks
{
    // A plan specifies at most one incoming slot per distinct new block. After a
    // lost connection verify cached slots independently, including out-of-order writes.
    internal static void Fill(FileStream file,long prior,Edit edit,FetchBlock fetch,Job job,int parallel,
        Action<long,long> report,FileStream? source=null)
    {
        var payload=edit.Next??throw PatchLedger.Damaged();
        long done=0,total=edit.Delta?.Redo??payload.Length;
        if((source!=null)!=(edit.Local!=null))throw PatchLedger.Damaged();
        IEnumerable<(DepotManifest.ChunkData Part,long Offset,long Local)> Parts(){
            for(int i=0;i<payload.Chunks.Length;i++){
                var part=payload.Chunks[i];
                if(edit.Delta==null){yield return(part,(long)part.Offset,edit.Local?.Source[i]??-1);continue;}
                var value=edit.Delta.Values[Convert.ToHexString(part.ChunkID!)];
                if(value.Old==null&&value.New!.Value.Offset==(long)part.Offset)
                    yield return(part,value.Slot,-1);
            }
        }
        async ValueTask Write((DepotManifest.ChunkData Part,long Offset,long Local) row,CancellationToken ct)
        {
            await job.WaitAsync(ct);
            var part=row.Part;
            int size=checked((int)part.UncompressedLength);long offset=row.Offset;
            await job.PaceAsync(size,ct);
            var buffer=ArrayPool<byte>.Shared.Rent(size);
            try{
                bool valid=false;
                if(prior>=offset+size){
                    Bytes.Read(file,offset,buffer.AsSpan(0,size));
                    valid=Hashing.MatchesChunk(buffer.AsSpan(0,size),part.ChunkID);
                }
                if(!valid){
                    if(row.Local>=0){
                        Bytes.Read(source!,row.Local,buffer.AsSpan(0,size));
                        if(!Hashing.MatchesChunk(buffer.AsSpan(0,size),part.ChunkID))
                            throw PatchStore.Changed();
                    }else{
                        var bytes=await fetch(payload.Depot,part,buffer,ct);
                        if(bytes!=size||!Hashing.MatchesChunk(buffer.AsSpan(0,size),part.ChunkID))
                            throw new InvalidDataException(L.S("Steam вернул неполный блок."));
                    }
                    ct.ThrowIfCancellationRequested();
                    Bytes.Write(file,offset,buffer.AsSpan(0,size));
                }
                report(Interlocked.Add(ref done,size),total);
            }finally{ArrayPool<byte>.Shared.Return(buffer);}
        }
        Parallel.ForEachAsync(Parts(),new ParallelOptions{CancellationToken=job.Token,MaxDegreeOfParallelism=Math.Clamp(parallel,1,6)},Write)
            .GetAwaiter().GetResult();
        if(done!=total)throw PatchLedger.Damaged();
        file.Flush(true);
    }
}
