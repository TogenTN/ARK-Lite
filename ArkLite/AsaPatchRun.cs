using ArkLite.Delta;
namespace ArkLite;

// Both interactive and unattended updates enter the same preflight, approval,
// block verification, recovery and Steam hand-off code.
internal sealed record AsaPatchSource(ulong Owner,Func<Selection,CancellationToken,Task<ReleaseInfo>> Release,
    Func<Selection,ReleaseInfo,Action<string>,CancellationToken,Task<TransferPlan>> Plan,FetchBlock Read):IAsyncDisposable
{
    internal IAsyncDisposable? Session {get;init;}
    public ValueTask DisposeAsync()=>Session?.DisposeAsync()??ValueTask.CompletedTask;
    internal static AsaPatchSource From(SteamSession session)=>new(session.Owner,session.ReleaseAsync,
        async (sel,release,status,ct)=>{
            var depots=await session.PrepareAsync(release,status,ct);
            status(L.S("Проверяю состав и размеры пакетов…"));
            return TransferPlan.BuildPlan(sel,release,depots);
        },session.ReadAsync);
}

internal sealed record AsaPatchRun(AsaInstall Game,Selection Selection,uint Requested,string Record,TransferPlan Before,PatchLedger? Pending)
{
    internal static AsaPatchRun Inspect(Library lib,uint requested,PatchLedger? pending,string client,Action guard,CancellationToken ct)
    {
        guard();ct.ThrowIfCancellationRequested();
        var game=AsaInstall.Read(lib)??throw PatchCommit.Busy();
        if(!lib.IsAsa||PatchLedger.Pending(lib)!=(pending!=null)||pending!=null&&pending.Library!=lib)throw PatchLedger.Damaged();
        uint build=pending?.Plan.After.Build??requested;
        string mark=PatchLedger.Digest(lib.Acf);
        PatchCommit.Check(game,SteamFiles.ReadKv(lib.Acf)["LastOwner"].AsUnsignedLong(),build);
        var sel=AsaCatalog.Pick(game.Depots.Select(d=>d.Id));sel.Validate();
        var before=pending?.Plan.Before??PatchIndex.Installed(client,game,ct);
        if(!PatchIndex.Matches(before,game)||PatchLedger.Digest(lib.Acf)!=mark)throw PatchLedger.Damaged();
        return new(game,sel,build,mark,before,pending);
    }
    static IOException Changed()=>new(L.S("Версия в Steam изменилась. Если обновление прервано, верни прежнюю версию и проверь снова."));
    internal static bool Same(ReleaseInfo a,ReleaseInfo b)=>a.App==b.App&&a.Build==b.Build&&a.Depots.SequenceEqual(b.Depots);
    internal async Task<bool> Execute(AsaPatchSource source,Job job,Action guard,Action<string> status,
        Func<PatchQuote,long,Task<bool>> approve,int parallel,ReleaseInfo? announced=null)
    {
        var ct=job.Token;var lib=Game.Lib;
        void Ready(){
            guard();ct.ThrowIfCancellationRequested();
            if(PatchLedger.Digest(lib.Acf)!=Record)throw PatchCommit.Busy();
        }
        Ready();
        PatchCommit.Check(Game,source.Owner,Requested);
        var release=await source.Release(Selection,ct);
        if(!PatchIndex.Available(release,Game)||release.Build!=Requested||
            announced!=null&&!Same(announced,release))throw Changed();
        Ready();
        var target=await source.Plan(Selection,release,status,ct);
        // PICS and a manifest may report different network size estimates.
        // The authenticated plan determines the actual blocks and the budget.
        if(target.Build!=release.Build||target.Depots.Length!=release.Depots.Length||
           target.Depots.Zip(release.Depots).Any(pair=>pair.First.Pack!=pair.Second.Pack||
              pair.First.Gid!=pair.Second.Gid||pair.First.Branch!=pair.Second.Branch||
              pair.Second.Size>0&&pair.First.Size!=pair.Second.Size))throw Changed();
        var plan=Pending?.Plan??PatchSet.Compare(Before,target,p=>PatchSet.OnDisk(lib,p),Storage.Cluster(lib.Root),ct);
        if(Pending==null){
            if(!await approve(PatchQuote.For(plan),lib.Free))return false;
            Ready();
            PatchTransaction.Preflight(lib,plan,ct);
        }
        void FinalCheck(){
            status(L.S("Повторно сверяю версию перед передачей в Steam…"));
            var current=source.Release(Selection,ct).GetAwaiter().GetResult();
            if(!Same(current,release))throw Changed();
        }
        FinalCheck();Ready();
        using var created=Pending!=null?null:PatchLedger.Begin(lib,plan,Record);
        var update=new PatchTransaction(Pending??created!,job,guard);
        update.Forward(target,source.Owner,source.Read,FinalCheck,parallel);
        return true;
    }
}
