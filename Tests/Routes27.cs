using System.IO;
namespace ArkLite.Delta;

// Walk every real manifest boundary in both directions without writing hundreds of GB.
// Independent oracle: each read must resolve to a known, wholly surviving plaintext block
// or a live vault slot. This does not claim that the corresponding bytes were read.
internal static class RouteCheck
{
    internal sealed record Result(long Pieces,long Copied,long CacheWrites);
    static void Require(bool ok)
    {
        if(!ok)throw new InvalidDataException("Нарушена доступность исходного блока.");
    }
    internal static Result Verify(Plan p)
    {
        var old=p.Before.Blocks.ToDictionary(b=>b.Offset);
        var current=p.After.Blocks.ToDictionary(b=>b.Offset);
        long edge=0;
        foreach(var set in p.Values.Values.Where(v=>v.Slot>=0).GroupBy(v=>v.Slot).OrderBy(set=>set.Key)){
            Require(set.Key>=edge);
            edge=set.Key+set.Max(v=>v.Size);
            Require(edge<=p.Vault);
            if(set.Key<p.Permanent) Require(set.Count()==1 && set.Single().UniqueSide && edge<=p.Permanent);
        }
        long pieces=0,writes=0,cacheWrites=0;
        foreach(bool forward in new[]{true,false}){
            var data=forward?p.After:p.Before;
            var live=p.Values.Values.Where(v=>v.UniqueSide).ToDictionary(v=>v.Slot,v=>v.Hash);
            long total=0,changed=0;
            for(int step=0;step<p.Steps;step++){
                int k=forward?step:p.Steps-step-1;
                long left=(long)p.Width*k,right=left+p.Width;
                var entering=(forward?p.Start:p.End).GetValueOrDefault(k);
                if(entering!=null)foreach(var v in entering){
                    var from=(forward?v.Old:v.New)!.Value;
                    Require(forward?from.Offset>=left:from.End<=right);
                    Require((forward?old:current)[from.Offset].Hash==v.Hash);
                    Require(live.TryAdd(v.Slot,v.Hash));
                    if(forward)cacheWrites+=v.Size;
                }
                for(int i=data.At(left);i<data.Blocks.Length;i++){
                    var b=data.Blocks[i];if(b.Offset>=right)break;
                    long length=Math.Min(b.End,right)-Math.Max(b.Offset,left);
                    Require(length>0);
                    total+=length;pieces++;
                    if(p.Keep.Contains(b.Offset)){
                        Require(current[b.Offset].Hash==b.Hash && old[b.Offset].Hash==b.Hash);
                        continue;
                    }
                    var (vault,offset)=p.Values[b.Hash].Locate(left,right);
                    if(vault) Require(live.TryGetValue(offset,out var hash)&&hash==b.Hash);
                    else if(p.Keep.Contains(offset)) Require(current[offset].Hash==b.Hash&&old[offset].Hash==b.Hash);
                    else if(offset>=right) Require(old[offset].Hash==b.Hash);
                    else Require(offset+b.Size<=left && current[offset].Hash==b.Hash);
                    changed+=length;
                }
                var leaving=(forward?p.End:p.Start).GetValueOrDefault(k);
                if(leaving!=null)foreach(var v in leaving)Require(live.Remove(v.Slot,out var hash)&&hash==v.Hash);
            }
            Require(total==data.Length&&changed==data.Length-p.Fixed);
            Require(live.Count==p.Values.Values.Count(v=>v.UniqueSide));
            if(forward)writes=changed;
        }
        return new(pieces,writes,cacheWrites);
    }
}
