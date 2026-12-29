using System.Buffers;
using ArkLite.Delta;
namespace ArkLite;

// The staging area may be incomplete or interrupted. Every promoted block must
// match the new Steam list. Transfer checks each candidate once more and fetches
// any missing block. This routine never opens or writes installed game files.
internal static class AsaRelocate
{
    internal static long Reuse(FileStream file,Payload prior,Payload next,Library lib,Action wait,Job job)
    {
        if(!lib.IsAsa||!Edit.Suitable(prior,next)||prior.Name!=next.Name||file.Length>prior.Length||
           !StringComparer.OrdinalIgnoreCase.Equals(file.Name,Path.Combine(lib.Parts,
               AsaPartial.PartialName(next.Name,Convert.ToHexString(next.Digest)))))throw new InvalidDataException();
        var old=Edit.LayoutOf(prior);var target=Edit.LayoutOf(next);
        old.Validate();target.Validate();
        long available=file.Length,limit=Math.Min(available,next.Length);
        bool sparse=File.GetAttributes(file.Name).HasFlag(FileAttributes.SparseFile);
        var locations=new Dictionary<string,Block>(StringComparer.Ordinal);
        foreach(var row in old.Blocks)if(row.End<=available)locations.TryAdd(row.Hash,row);
        var moves=new List<(Block From,Block To)>();
        var uses=new Dictionary<long,int>();
        long total=0,done=0,saved=0;
        int largest=0;
        foreach(var block in target.Blocks){
            if(block.End>limit)break;
            if(!locations.TryGetValue(block.Hash,out var source)||source.Size!=block.Size)continue;
            int i=old.At(block.Offset);
            if(i<old.Blocks.Length&&old.Blocks[i].Offset==block.Offset&&old.Blocks[i].Hash==block.Hash)continue;
            moves.Add((source,block));
            uses[source.Offset]=uses.GetValueOrDefault(source.Offset)+1;
            total+=source.Size;largest=Math.Max(largest,source.Size);
        }
        if(moves.Count==0)return 0;
        // Copy leftward runs from the beginning and rightward runs from the end.
        // Save still-needed sources where opposite shifts overlap. Bound memory
        // even for a complete shuffle. A source that no longer matches is skipped.
        var carry=new Dictionary<long,byte[]>();
        var pool=ArrayPool<byte>.Shared;
        var scratch=pool.Rent(largest);
        const int budget=32<<20;
        int held=0;
        long nextRoom=0;
        var title=L.S("Сверяю загрузку с новой версией");
        string name=Path.GetFileName(next.Name);
        try{
            foreach(var (from,to) in moves.Where(x=>x.From.Offset>x.To.Offset)
                        .Concat(moves.AsEnumerable().Reverse().Where(x=>x.From.Offset<x.To.Offset))){
                wait();
                done+=to.Size;
                if(job.Due)job.Report(new(title,name,done,total));
                var bytes=scratch.AsSpan(0,from.Size);
                if(carry.TryGetValue(from.Offset,out var existing))existing.AsSpan(0,from.Size).CopyTo(bytes);
                else Bytes.Read(file,from.Offset,bytes);
                if(--uses[from.Offset]==0&&carry.Remove(from.Offset,out var finished)){
                    held-=finished.Length;pool.Return(finished);
                }
                if(Block.Id(bytes)!=to.Hash)continue;
                if(sparse&&saved>=nextRoom){
                    Storage.RequireSpace(lib.Root,128L<<20);nextRoom=saved+(64L<<20);
                }
                for(int i=old.At(to.Offset);i<old.Blocks.Length&&old.Blocks[i].Offset<to.End;i++){
                    var overlap=old.Blocks[i];
                    if(uses.GetValueOrDefault(overlap.Offset)<=0||carry.ContainsKey(overlap.Offset)||overlap.Size>budget-held)continue;
                    var rental=pool.Rent(overlap.Size);
                    if(rental.Length>budget-held){pool.Return(rental);continue;}
                    carry.Add(overlap.Offset,rental);held+=rental.Length;
                    Bytes.Read(file,overlap.Offset,rental.AsSpan(0,overlap.Size));
                }
                if(sparse)SparseStream.WriteReplacement(file,to.Offset,bytes);
                else Bytes.Write(file,to.Offset,bytes);
                saved+=to.Size;
            }
            file.Flush(true);
            return saved;
        }finally{
            foreach(var entry in carry.Values)pool.Return(entry);
            pool.Return(scratch);
        }
    }
}
