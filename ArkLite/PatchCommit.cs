using SteamKit2;
namespace ArkLite.Delta;

// Only for the same owner's verified public build and exactly the installed depots.
// Never infer a successful download from a build number. The caller checks every file
// and re-reads the authenticated Steam release before creating the replacement record.
internal static class PatchCommit
{
    internal static IOException Busy()=>new(L.S("Выйди из Steam на ПК, закрой игру и сервер. Начатую в Steam загрузку закончи в Steam."));
    // Steam may rewrite play and schedule counters on restart. Before publication
    // a counter-only change permits offline undo. After publication the client can
    // verify and finish the new installation, without rewriting the new counters.
    // Forward changes always require the exact original record.
    internal static string RollbackRecord(Library lib)=>StableFields(SteamFiles.ReadKv(lib.Acf));
    static string StableFields(KeyValue meta)
    {
        if(meta.Children.Select(x=>x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=meta.Children.Count)
            throw PatchLedger.Damaged();
        meta.Children.RemoveAll(item=>(item.Name is "LastPlayed" or "ScheduledAutoUpdate" or "AutoUpdateBehavior" or
            "AllowOtherDownloadsWhileRunning")&&item.Children.Count==0&&
            ulong.TryParse(item.Value,NumberStyles.None,CultureInfo.InvariantCulture,out _));
        using var normalized=new MemoryStream();
        meta.SaveToStream(normalized,false);
        return PatchLedger.Hash(normalized.ToArray());
    }
    internal static string ForRollback(PatchLedger ledger)
    {
        var lib=ledger.Library;
        string current=PatchLedger.Digest(lib.Acf);
        if(current==ledger.Header.Acf)return current;
        if(ledger.Header.RollbackRecord==null||RollbackRecord(lib)!=ledger.Header.RollbackRecord)throw Busy();
        var actual=AsaInstall.Read(lib)??throw Busy();
        if(!PatchIndex.Matches(ledger.Plan.Before,actual))throw Busy();
        Check(actual,SteamFiles.ReadKv(lib.Acf)["LastOwner"].AsUnsignedLong(),ledger.Plan.After.Build);
        return current;
    }
    internal static void Quiet(Library lib)
    {
        var active=GameActivity.Read();
        if(!lib.IsAsa||active.Ascended||active.Steam||lib.IsTransferring)throw Busy();
        var roots=SteamFiles.Libraries(SteamFiles.Root()).Select(x=>x.For(AsaInstall.Id)).ToArray();
        if(!roots.Any(x=>StringComparer.OrdinalIgnoreCase.Equals(x.Root,lib.Root))||
            roots.Any(x=>!StringComparer.OrdinalIgnoreCase.Equals(x.Root,lib.Root)&&(x.IsTransferring||File.Exists(x.Acf))))throw Busy();
    }
    internal static void Check(AsaInstall game,ulong owner,uint target)
    {
        var lib=game.Lib;
        if(!lib.IsAsa||!game.Present||game.Build==0||game.State is not (4 or 6)||
            game.Target!=0&&game.Target!=game.Build&&game.Target!=target||lib.IsTransferring)throw Busy();
        var kv=SteamFiles.ReadKv(lib.Acf);
        if(owner==0||kv["LastOwner"].AsUnsignedLong()!=owner)
            throw new IOException(L.S("Подтверди вход с того же аккаунта Steam, на котором установлена Ascended."));
        bool unstarted=game.State==6&&game.Staged==0&&kv["BytesDownloaded"].AsLong()==0;
        if(!string.Equals(kv.Name,"AppState",StringComparison.OrdinalIgnoreCase)||
           kv["appid"].AsUnsignedInteger()!=AsaInstall.Id||kv["buildid"].AsUnsignedInteger()!=game.Build||
           kv["StagingSize"].AsLong()!=0||kv["BytesStaged"].AsLong()!=game.Staged||kv["BytesToStage"].AsLong()!=game.Stage||
           !unstarted&&(game.Staged!=game.Stage||kv["BytesDownloaded"].AsLong()!=kv["BytesToDownload"].AsLong())||
           kv["StateFlags"].AsUnsignedInteger()!=game.State||kv["TargetBuildID"].AsUnsignedInteger()!=game.Target||
           kv["StagedDepots"].Children.Count!=0||kv["DownloadingDepots"].Children.Count!=0||
           kv["InstalledDepots"].Children.Count!=game.Depots.Length)throw Busy();
        foreach(var name in new[]{"MountedConfig","UserConfig"}){
            var beta=kv[name]["BetaKey"].Value;
            if(!string.IsNullOrWhiteSpace(beta)&&!string.Equals(beta,"public",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(L.S("Для экономного обновления нужна основная версия Ascended."));
        }
        static void Unique(KeyValue item,int depth){
            if(depth>12||item.Children.Count>4096||item.Children.Select(c=>c.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=item.Children.Count)
                throw PatchLedger.Damaged();
            foreach(var child in item.Children)Unique(child,depth+1);
        }
        Unique(kv,0);
    }
    static void Set(KeyValue item,string name,long value)=>SetText(item,name,value.ToString(CultureInfo.InvariantCulture));
    static void SetText(KeyValue item,string name,string value)
    {
        var child=item.Children.SingleOrDefault(x=>string.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase));
        if(child==null)item.Children.Add(new(name,value));
        else if(child.Children.Count!=0)throw PatchLedger.Damaged();
        else child.Value=value;
    }
    internal static byte[] Updated(PatchLedger ledger,ulong owner)
    {
        var lib=ledger.Library;var plan=ledger.Plan;
        var game=AsaInstall.Read(lib)??throw Busy();
        Check(game,owner,plan.After.Build);
        if(!PatchIndex.Matches(plan.Before,game)||PatchLedger.Digest(lib.Acf)!=ledger.Header.Acf)throw Busy();
        var meta=SteamFiles.ReadKv(lib.Acf);
        foreach(var dep in plan.After.Depots){
            var existing=meta["InstalledDepots"][dep.Pack.Depot.ToString(CultureInfo.InvariantCulture)];
            if(existing["dlcappid"].AsUnsignedInteger()!=dep.Pack.Dlc||existing["manifest"].AsUnsignedLong()==0)throw Busy();
            SetText(existing,"manifest",dep.Gid.ToString(CultureInfo.InvariantCulture));Set(existing,"size",dep.Size);
        }
        Set(meta,"buildid",plan.After.Build);Set(meta,"TargetBuildID",plan.After.Build);
        Set(meta,"LastUpdated",DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        Set(meta,"SizeOnDisk",plan.After.Logical);Set(meta,"StateFlags",4);Set(meta,"UpdateResult",0);
        Set(meta,"BytesToDownload",plan.Network);Set(meta,"BytesDownloaded",plan.Network);
        Set(meta,"BytesToStage",plan.Logical);Set(meta,"BytesStaged",plan.Logical);
        using var output=new MemoryStream();
        meta.SaveToStream(output,false);
        byte[] bytes=output.ToArray();
        var reloaded=KeyValue.LoadFromString(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'));
        static bool Equal(KeyValue a,KeyValue b)=>a.Name==b.Name&&a.Value==b.Value&&a.Children.Count==b.Children.Count&&
            a.Children.Zip(b.Children).All(t=>Equal(t.First,t.Second));
        if(reloaded==null||!Equal(meta,reloaded))throw PatchLedger.Damaged();
        return bytes;
    }
    internal static void Publish(PatchLedger ledger,ulong owner,Action check,Action<string> trace)
    {
        var lib=ledger.Library;
        check();
        string file=ledger.PathOf("target.acf"),backup=ledger.PathOf("original.acf");
        PathRules.CheckNoLinks(file);PathRules.CheckNoLinks(backup);
        if(ledger.Position.Phase==PatchPhase.Publishing){
            if(PatchLedger.Digest(lib.Acf)==ledger.Position.FinalHash){Confirm(ledger);return;}
            if(File.Exists(file)&&PatchLedger.Digest(file)==ledger.Position.FinalHash)File.Delete(file);
        }
        byte[] next=Updated(ledger,owner);
        string hash=PatchLedger.Hash(next);
        var durable=KeyValue.LoadFromString(Encoding.UTF8.GetString(next).TrimStart('\uFEFF'))??throw PatchLedger.Damaged();
        ledger.Record(ledger.Plan.Changes.Length,PatchPhase.Publishing,hash,StableFields(durable));
        var temp=ledger.PathOf(Guid.NewGuid().ToString("N")+".tmp");
        using(var stream=PatchStore.At(temp,create:true)){stream.Write(next);stream.Flush(true);}
        File.Move(temp,file,false);
        trace("commit-ready");
        check();
        if(PatchLedger.Digest(lib.Acf)!=ledger.Header.Acf||PatchLedger.Digest(file)!=hash||File.Exists(backup))throw Busy();
        File.Replace(file,lib.Acf,backup,false);
        trace("commit-replaced");
        Confirm(ledger);
    }
    internal static bool IsPublished(PatchLedger ledger)
    {
        if(ledger.Position.Phase is not (PatchPhase.Publishing or PatchPhase.Complete))return false;
        if(PatchLedger.Digest(ledger.Library.Acf)==ledger.Position.FinalHash)return true;
        if(ledger.Position.FinalRecord==null||RollbackRecord(ledger.Library)!=ledger.Position.FinalRecord)return false;
        var game=AsaInstall.Read(ledger.Library)??throw Busy();
        Check(game,SteamFiles.ReadKv(game.Lib.Acf)["LastOwner"].AsUnsignedLong(),ledger.Plan.After.Build);
        return game.Ready&&PatchIndex.Matches(ledger.Plan.After,game);
    }
    internal static void Confirm(PatchLedger ledger)
    {
        var installed=AsaInstall.Read(ledger.Library);
        if(installed is not {Ready:true}||!PatchIndex.Matches(ledger.Plan.After,installed)||
           !IsPublished(ledger))throw PatchLedger.Damaged();
        ledger.Record(ledger.Plan.Changes.Length,PatchPhase.Complete,ledger.Position.FinalHash,ledger.Position.FinalRecord);
    }
    internal static void SparseReceipt(PatchLedger ledger,Edit edit,PatchProof proof)
    {
        if(!proof.Sparse||edit.Delta==null||proof.Original==null)throw PatchLedger.Damaged();
        var path=ledger.Target(edit);
        using var file=PatchStore.At(path,proof.Original,readOnly:true);
        if(!AsaWrite.Large(edit.Name,file.Length)||!File.GetAttributes(path).HasFlag(FileAttributes.SparseFile))
            throw PatchStore.Changed();
        var stamp=Storage.Identify(file.SafeFileHandle);
        var log=Path.Combine(ledger.Library.Work,"sparse-v1.tsv");
        if(Journal.ReadPath(log).GetValueOrDefault(edit.Name)?.Id==stamp.Stamp)return;
        using var journal=new Journal(log);
        if(Storage.Allocated(path)<file.Length)journal.Set(edit.Name,stamp,PackMode.Fast);
        else journal.Set(edit.Name,stamp,null);
    }
    internal static void SaveReceipts(PatchLedger ledger)
    {
        if(ledger.Position.Phase!=PatchPhase.Complete)throw PatchLedger.Damaged();
        PatchIndex.SaveCurrent(ledger.Library,ledger.Plan.After);
        AsaReceipt.Save(ledger.Library,ledger.Plan.After);
        for(int i=0;i<ledger.Plan.Changes.Length;i++){
            var edit=ledger.Plan.Changes[i];
            if(!File.Exists(ledger.Slot(i,".id")))continue;
            var proof=ledger.Proof(i);
            if(proof.Sparse){SparseReceipt(ledger,edit,proof);continue;}
            if(edit.Delta!=null||edit.Next is not {} next||!AsaWrite.Small(next.Name,next.Length))continue;
            if(proof.Repack is not {} mode)continue;
            var path=ledger.Target(edit);
            using var file=PatchStore.At(path,proof.Stage,readOnly:true);
            if(Storage.Mode(path)!=mode)continue;
            var stamp=Storage.Identify(file.SafeFileHandle);
            var log=ledger.Library.Journal;
            if(Journal.ReadPath(log).GetValueOrDefault(edit.Name)?.Id==stamp.Stamp)continue;
            using var journal=new Journal(log);
            journal.Set(edit.Name,stamp,mode);
        }
    }
}
