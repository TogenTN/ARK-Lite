using ArkLite.Delta;
using SteamKit2;
namespace ArkLite;

internal sealed record AsaAuditResult(int Checked,long Bytes,string[] Failed,long? EmptyBytes=null);
internal sealed record AsaEstimate(long Network,long Reuse,long Free,long Changed,int Count);

internal static class AsaAudit
{
    static void Idle(AsaInstall game)
    {
        if(!game.Ready||!game.Lib.IsAsa||AsaInstall.Active()||game.Lib.IsTransferring||
           PatchLedger.Pending(game.Lib)||AsaInstall.Read(game.Lib)?.Mark!=game.Mark)
            throw new IOException(L.S("Для проверки закрой игру и сервер. Дождись окончания загрузок Steam."));
    }
    // Read-only. Avoid denying write/delete sharing on a live Steam library.
    // Revalidate identities after each hash and stop if Steam starts updating.
    internal static AsaAuditResult Check(AsaInstall game,TransferPlan plan,Job job,AsaItem[]? largeFiles=null,bool quiet=false)
    {
        job.Token.ThrowIfCancellationRequested();
        Idle(game);
        PatchIndex.Validate(plan);
        if(!PatchIndex.Matches(plan,game))throw PatchStore.Changed();
        var candidates=(largeFiles??[]).Where(i=>i.Large&&i.Eligible&&AsaWrite.Large(i.Relative,i.Size))
            .ToDictionary(i=>i.Relative,i=>i.Stamp,StringComparer.OrdinalIgnoreCase);
        var stamps=new (string Path,FileIdentity Id)?[plan.Files.Length];
        long done=0,bytes=0,total=plan.Logical,emptyBytes=0;
        int count=0,measured=0;
        long next=0;
        object gate=new();
        void Watch(){
            job.WaitAsync().GetAwaiter().GetResult();
            if(Environment.TickCount64<Volatile.Read(ref next))return;
            lock(gate){
                if(Environment.TickCount64<next)return;
                Idle(game);Volatile.Write(ref next,Environment.TickCount64+1250);
            }
        }
        var title=L.S("Проверка файлов");
        void Verify(int index)
        {
            Watch();
            var item=plan.Files[index];
            string name=Path.GetFileName(item.Name);
            string path=PathRules.FileUnder(game.Root,item.Name);
            long credited=0,emptyRanges=0;
            void Progress(long current)
            {
                Watch();
                job.Pace(current-credited);Interlocked.Add(ref done,current-credited);credited=current;
                if(job.Due)lock(gate){
                    if(job.Due)job.Report(new(title,name,Interlocked.Read(ref done),total,Files:Volatile.Read(ref count)));
                }
            }
            void Measure(long offset,ReadOnlyMemory<byte> data)
            {
                if(SparseStream.ZeroBlocks(data.Span,offset) is {} ranges)
                    foreach(var (start,end) in ranges)emptyRanges+=end-start;
            }
            try{
                PathRules.CheckNoLinks(path);
                using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,1,FileOptions.SequentialScan);
                var id=Storage.EnsureLocation(file.SafeFileHandle,path);
                if(file.Length!=item.Length)throw new InvalidDataException();
                bool estimate=candidates.TryGetValue(item.Name,out var stamp)&&stamp==id;
                var hash=Bytes.Check(file,item.Length,HashAlgorithmName.SHA1,job.Token,Progress,estimate?Measure:null);
                bool empty=item.Length==0&&item.Digest.All(b=>b==0);
                if(!empty&&hash!=Convert.ToHexString(item.Digest)||Storage.EnsureLocation(file.SafeFileHandle,path)!=id)
                    throw new InvalidDataException();
                stamps[index]=(path,id);
                Interlocked.Add(ref bytes,item.Length);
                if(estimate){Interlocked.Add(ref emptyBytes,emptyRanges);Interlocked.Increment(ref measured);}
            }catch(Exception ex)when(ex is IOException or InvalidDataException or UnauthorizedAccessException or Win32Exception){
                Idle(game);
            }
            Interlocked.Add(ref done,item.Length-credited);
            Interlocked.Increment(ref count);
        }
        // Keep two independent files in flight only on an SSD. Each file has
        // its own sequential reader and digest. A single huge file stays serial.
        bool parallel=!quiet&&Hashing.CanReadPair(game.Root,total);
        if(parallel)Parallel.For(0,plan.Files.Length,new ParallelOptions{MaxDegreeOfParallelism=2,CancellationToken=job.Token},Verify);
        else for(int i=0;i<plan.Files.Length;i++)Verify(i);
        // Report failures in manifest order, regardless of worker scheduling.
        var errors=new List<string>();
        for(int i=0;i<stamps.Length;i++){
            Watch();
            if(stamps[i] is not {} entry){errors.Add(plan.Files[i].Name);continue;}
            PathRules.CheckNoLinks(entry.Path);
            using var file=new FileStream(entry.Path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,1);
            if(Storage.EnsureLocation(file.SafeFileHandle,entry.Path)!=entry.Id)throw PatchStore.Changed();
        }
        Idle(game);
        job.Token.ThrowIfCancellationRequested();
        job.Report(new(title,L.S("Готово"),done,total,Files:count),true);
        return new(count,bytes,errors.ToArray(),errors.Count==0&&measured>0&&measured==candidates.Count?emptyBytes:null);
    }

    // Only the last historical quote is cached. Never retain the hundreds of
    // thousands of chunk objects, transfer plans, credentials or file handles.
    // This is not an input to the installer or its free-space checks.
    sealed record QuoteKey(string Mark,long Changed,int Cluster,string Inputs);
    sealed record Quote(QuoteKey Key,AsaEstimate Result);
    static Quote? recent;
    internal static AsaEstimate Estimate(AsaReport report,string client,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var game=report.Game;
        var files=AsaCompare.Locate(client,game,ct);
        InvalidDataException Missing()=>new(L.S("В кэше Steam нет двух сопоставимых версий."));
        if(!game.Ready||report.Changed is not >0)throw Missing();
        var pairs=new List<(AsaCompare.Cached Current,AsaCompare.Cached Previous)>();
        AsaCompare.Cached? priorBase=null,currentBase=null;
        foreach(var depot in game.Depots.OrderBy(d=>d.Id==AsaInstall.Base?0:d.Id)){
            ct.ThrowIfCancellationRequested();
            var now=files.SingleOrDefault(x=>x.Id==depot.Id&&x.Gid==depot.Manifest)??throw Missing();
            var earlier=files.Where(x=>x.Id==depot.Id&&x.When<now.When&&x.Gid!=depot.Manifest).MaxBy(x=>x.When)??throw Missing();
            priorBase??=earlier;currentBase??=now;
            if((now.When-currentBase.When).Duration()>TimeSpan.FromMinutes(5)||
                (earlier.When-priorBase.When).Duration()>TimeSpan.FromMinutes(5))throw Missing();
            pairs.Add((now,earlier));
        }
        int cluster=Storage.Cluster(game.Root);
        var mark=game.Mark;
        QuoteKey? Fingerprint(){
            // Missing or unreadable optional receipts must not prevent the
            // normal SteamKit fallback. In that case simply skip this cache.
            string Hash(string path,long limit){
                ct.ThrowIfCancellationRequested();PathRules.CheckNoLinks(path);
                using var file=SingleFile.OpenStable(path);
                if(file.Length<32||file.Length>limit)throw Missing();
                return Convert.ToHexString(Hashing.Hash(file,HashAlgorithmName.SHA256,ct));
            }
            var key=new StringBuilder();
            var receipt=PatchIndex.Receipt(game.Lib);
            PathRules.CheckNoLinks(receipt);
            try{
                if(File.Exists(receipt))key.Append(Hash(receipt,PatchIndex.MaxSize));
                foreach(var (now,earlier) in pairs){
                    key.Append('/').Append(now.Id).Append('/').Append(earlier.Gid).Append('/');
                    key.Append(Hash(now.Path,48<<20)).Append(Hash(earlier.Path,48<<20));
                }
            }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or Win32Exception or InvalidDataException){return null;}
            return new(mark,report.Changed.Value,cluster,key.ToString());
        }
        var key=Fingerprint();
        ct.ThrowIfCancellationRequested();
        if(key!=null&&Volatile.Read(ref recent) is {} saved&&saved.Key==key){
            if(AsaInstall.Read(game.Lib)?.Mark!=mark)throw Missing();
            return saved.Result;
        }
        var current=PatchIndex.Installed(client,game,ct);
        if(!PatchIndex.Matches(current,game))throw Missing();
        var prior=new List<Entitlement>();
        foreach(var depot in current.Depots){
            ct.ThrowIfCancellationRequested();
            var earlier=pairs.Single(p=>p.Current.Id==depot.Pack.Depot).Previous;
            PathRules.CheckNoLinks(earlier.Path);
            using var input=SingleFile.OpenStable(earlier.Path);
            if(input.Length is <32 or >(48<<20))throw Missing();
            var m=DepotManifest.Deserialize(input);
            var source=new Published(depot.Pack,earlier.Gid,checked((long)m.TotalUncompressedSize),checked((long)m.TotalCompressedSize),"public");
            prior.Add(new(source,m));
        }
        var order=prior.ToArray();
        var previous=TransferPlan.BuildPlan(current.Selection,new(current.Build==1?2u:1u,order.Select(p=>p.Source).ToArray(),
            AsaInstall.Id),order);
        var simulation=PatchSet.Compare(previous,current,f=>f.Length,cluster,ct);
        if(simulation.Logical!=report.Changed||key!=null&&key!=Fingerprint()||AsaInstall.Read(game.Lib)?.Mark!=mark)throw Missing();
        ct.ThrowIfCancellationRequested();
        var result=new AsaEstimate(simulation.Network,simulation.Reuse,simulation.Recommended,simulation.Logical,simulation.Changes.Length);
        if(key!=null)Volatile.Write(ref recent,new(key,result));
        return result;
    }
}
