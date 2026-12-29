namespace ArkLite.Delta;

// Windows-compressed packages must stay intact until their replacements are
// verified. Reading them is still cheap compared with downloading them again.
internal sealed record LocalChunks(long[] Source,long Bytes,long Wire)
{
    internal static LocalChunks? Match(Payload? from,Payload? to)
    {
        if(from==null||to==null||from.Depot!=to.Depot||!AsaWrite.Small(from.Name,from.Length)||
           !AsaWrite.Small(to.Name,to.Length)||from.Chunks.Length>65536||to.Chunks.Length>65536)return null;
        var positions=new Dictionary<(string,uint),long>();
        foreach(var block in from.Chunks)
            positions.TryAdd((Convert.ToHexString(block.ChunkID!),block.UncompressedLength),(long)block.Offset);
        long reused=0,network=0;
        var source=new long[to.Chunks.Length];
        for(int i=0;i<source.Length;i++){
            var block=to.Chunks[i];
            if(positions.TryGetValue((Convert.ToHexString(block.ChunkID!),block.UncompressedLength),out long offset)){
                source[i]=offset;reused+=block.UncompressedLength;
            }else{
                source[i]=-1;network+=block.CompressedLength;
            }
        }
        return reused>0?new(source,reused,network):null;
    }
}

internal sealed record Edit(Payload? Old,Payload? Next,Plan? Delta,long Expansion)
{
    internal LocalChunks? Local{get;}=Delta==null?LocalChunks.Match(Old,Next):null;
    internal string Name=>(Next??Old!).Name;
    internal long Retained=>Delta is {} p?checked(p.Undo+p.Growth+Expansion+StateLog.Bytes):Next?.Length??0;
    internal long Transient=>Delta is {} p?p.Scratch+p.Redo:0;
    internal long Network=>Delta?.Wire??Local?.Wire??Next?.Chunks.Sum(c=>(long)c.CompressedLength)??0;
    internal long Size=>Math.Max(1,Math.Max(Old?.Length??0,Next?.Length??0));
    internal static Layout LayoutOf(Payload file)=>new(file.Length,
        file.Length==0?Block.Id([]):Convert.ToHexString(file.Digest),
        file.Chunks.Select(c=>new Block(checked((long)c.Offset),checked((int)c.UncompressedLength),
            Convert.ToHexString(c.ChunkID!),checked((int)c.CompressedLength))).ToArray());
    internal static bool Same(Payload a,Payload b)=>a.Length==b.Length&&a.Digest.AsSpan().SequenceEqual(b.Digest);
    internal static bool Suitable(Payload? old,Payload? next)=>old!=null&&next!=null&&
        AsaWrite.Asset(old.Name,old.Length)&&AsaWrite.Asset(next.Name,next.Length);
}

internal sealed record PatchSet(TransferPlan Before,TransferPlan After,Edit[] Changes,long Peak)
{
    internal long Recommended=>checked(Peak+Storage.Reserve);
    internal long Network=>Changes.Sum(x=>x.Network);
    internal long Logical=>Changes.Sum(x=>x.Next?.Length??0);
    internal long Reuse=>Changes.Sum(x=>x.Delta is {} p?p.Fixed+p.Moved:x.Local?.Bytes??0);
    internal long Units=>Changes.Sum(x=>x.Size);
    internal static PatchSet Compare(TransferPlan before,TransferPlan after,Func<Payload,long?> physical,
        int cluster=4096,CancellationToken ct=default)
    {
        PatchIndex.Validate(before);PatchIndex.Validate(after);
        bool mapOnly=after.Build==before.Build;
        if(!before.Selection.Items.SequenceEqual(after.Selection.Items)||cluster is <=0 or >2097152||
           mapOnly&&(!after.Depots.Zip(before.Depots).Any(pair=>pair.First.Pack.Dlc!=0&&pair.First.Gid!=pair.Second.Gid)||
             after.Depots.Zip(before.Depots).Any(pair=>pair.First.Pack.Dlc==0&&
                (pair.First.Gid!=pair.Second.Gid||pair.First.Size!=pair.Second.Size))))
            throw new InvalidDataException(L.S("Состав пакетов Steam изменился."));
        var old=before.Files.ToDictionary(f=>f.Name,StringComparer.OrdinalIgnoreCase);
        var result=new List<Edit>();
        foreach(var file in after.Files){
            ct.ThrowIfCancellationRequested();
            old.Remove(file.Name,out var prior);
            if(prior!=null&&Edit.Same(prior,file))continue;
            Plan? plan=null;
            long expansion=0;
            if(Edit.Suitable(prior,file)&&physical(prior!) is long allocated){
                expansion=Math.Max(0,prior!.Length-allocated);
                var candidate=new Plan(Edit.LayoutOf(prior),Edit.LayoutOf(file));
                if(candidate.Extra+expansion<file.Length)plan=candidate;
            }
            // Executables, new files, externally compressed files and small replacements
            // go through an ordinary verified side file. Only known data packs can use windows.
            result.Add(new(prior,file,plan,plan==null?0:expansion));
        }
        result.AddRange(old.Values.Select(prior=>new Edit(prior,null,null,0)));
        if(mapOnly&&result.Any(e=>e.Old?.Depot==AsaInstall.Base||e.Next?.Depot==AsaInstall.Base))
            throw new InvalidDataException(L.S("Состав пакетов Steam изменился."));
        if(result.Count>20000)throw new InvalidDataException(L.S("Состав пакетов Steam изменился."));
        var order=result.OrderByDescending(x=>x.Transient).ThenBy(x=>x.Name,StringComparer.Ordinal).ToArray();
        // The peak with all previous undo data retained also bounds reverse traversal.
        long peak=0,held=0;
        foreach(var step in order){
            long keep=Storage.Round(step.Retained,cluster)+4L*cluster;
            peak=Math.Max(peak,checked(held+keep+Storage.Round(step.Transient,cluster)));
            held=checked(held+keep);
        }
        long metadata=checked((64L<<20)+Estimate(before)+2*Estimate(after));
        return new(before,after,order,checked(peak+metadata));
    }
    static long Estimate(TransferPlan plan)=>plan.Files.Sum(p=>64L+Encoding.UTF8.GetByteCount(p.Name)+32L*p.Chunks.Length);
    internal static long? OnDisk(Library lib,Payload prior)
    {
        var name=PathRules.FileUnder(lib.Game,prior.Name);PathRules.CheckNoLinks(name);
        using var file=SingleFile.OpenStable(name,out var id);
        if(id.Size!=prior.Length)throw PatchStore.Changed();
        if((File.GetAttributes(name)&(FileAttributes.ReadOnly|FileAttributes.Encrypted|FileAttributes.Compressed))!=0||
            Storage.Mode(file.SafeFileHandle,name)!=null)return null;
        return PatchStore.Allocation(file);
    }
}
