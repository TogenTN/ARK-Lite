namespace ArkLite;
internal record Candidate(string Relative,long Length,long Disk,PackMode? Packed,Claim? Owner);
// A completed inventory is immutable. Build its totals once in the scan worker,
// so changing a compression option never enumerates the whole library on the UI thread.
internal sealed record Scan(Installed Install,IReadOnlyList<Candidate> Files,int Inaccessible)
{
    private Summary? summary;
    internal IReadOnlyList<Candidate> Files {get;init {field=value;summary=null;}}=Files;
    internal IReadOnlyDictionary<string,PackMode> NoSavings {get;init {field=value;summary=null;}}=
        new Dictionary<string,PackMode>(StringComparer.OrdinalIgnoreCase);
    internal int Cluster {get;init {field=value;summary=null;}}=4096;
    internal int MinimumMiB {get;init;}
    internal bool IsExpress=>MinimumMiB>0;
    internal long OutsideSaved {get;init;}
    internal long Deferred {get;init;}
    internal int DeferredCount {get;init;}
    internal DriveClass Drive {get;init;}
    internal long SavedBy(Candidate f)=>Math.Max(0,Storage.Round(f.Length,Cluster)-f.Disk);
    internal bool Handled(Candidate f,PackMode mode)=>f.Packed!=null||
        NoSavings.TryGetValue(f.Relative,out var attempted)&&attempted==SmartPack.For(mode,f.Relative,f.Length);
    sealed class Summary
    {
        internal long Total,OnDiskSaved,RestoreBytes,RestoreNeed,PackedSaved,Packed;
        internal int Owned,Finished;
        internal readonly long[] Tried=new long[5];
        internal readonly int[] Attempts=new int[5];
        internal Summary(Scan scan)
        {
            foreach(var file in scan.Files){
                long saved=scan.SavedBy(file);
                Total+=file.Length;OnDiskSaved+=saved;
                if(file.Owner!=null){Owned++;RestoreNeed+=saved;RestoreBytes+=file.Length;}
                if(file.Packed!=null){Packed+=file.Length;PackedSaved+=saved;Finished++;continue;}
                if(scan.NoSavings.Count==0||!scan.NoSavings.TryGetValue(file.Relative,out var tried))continue;
                if((uint)tried<4){Tried[(int)tried]+=file.Length;Attempts[(int)tried]++;}
                if(tried==SmartPack.For(PackMode.Smart,file.Relative,file.Length)){
                    Tried[(int)PackMode.Smart]+=file.Length;Attempts[(int)PackMode.Smart]++;
                }
            }
        }
    }
    Summary Stats=>summary??=new(this);
    internal long Remaining(PackMode mode)=>Stats.Total-Processed(mode);
    internal long Processed(PackMode mode)=>Stats.Packed+Stats.Tried[(int)mode];
    internal int HandledCount(PackMode mode)=>Stats.Finished+Stats.Attempts[(int)mode];
    internal long Saved=>OutsideSaved+Stats.OnDiskSaved;
    internal long Used=>Math.Max(0,Install.Raw-Saved);
    internal int Owned=>Stats.Owned;
    internal long RestoreNeed=>Stats.RestoreNeed;
    internal long RestoreBytes=>Stats.RestoreBytes;
    internal long PackedBytes=>Stats.Packed;
    internal long PackedSaved=>Stats.PackedSaved;
    internal long ToPack=>Stats.Total-Stats.Packed;
}
internal record Outcome(int Changed,int Skipped,long Saved,long Size,string? Warning=null)
{
    internal long AttemptedBytes {get;init;}
    internal int AttemptedCount {get;init;}
    internal long? TargetBytes {get;init;}
    internal long Credited {get;init;}
}

// The denominator includes existing WOF assets. Restarting after Stop verifies the
// files on disk and does not infer a percentage from an unfinished journal entry.
internal readonly record struct CompressionScope(long Existing,long Total,int Before,int Count,long SavedBefore)
{
    internal static CompressionScope Create(Scan scan,bool restore,PackMode mode)
    {
        if(restore)return new(0,scan.RestoreBytes,0,scan.Owned,0);
        long packed=scan.Processed(mode);
        return new(packed,packed+scan.Remaining(mode),scan.HandledCount(mode),scan.Files.Count,
            scan.PackedSaved);
    }
    internal Meter Update(string title,string detail,long done,long saved,int files)=>
        new(title,L.F($"{Before+files:N0} из {Count:N0}  ·  {detail}"),
            Existing+done,Total,SavedBefore+saved,Before+files,Prior:Existing);
}
internal static class Maintenance
{
    private const FileAttributes Excluded=FileAttributes.ReparsePoint|FileAttributes.Encrypted|FileAttributes.SparseFile|FileAttributes.Compressed|FileAttributes.ReadOnly|FileAttributes.Offline;
    internal static Scan Analyze(Installed active,Job job,bool quiet=false)
    {
        job.Token.ThrowIfCancellationRequested();
        if(!active.Complete||!active.Branch.HasValue)throw new IOException(L.S("Сначала заверши установку поддерживаемой версии в Steam."));
        var lib=active.Lib;
        PathRules.RequireNtfs(lib.Game);
        var notes=new Dictionary<string,Claim>(StringComparer.OrdinalIgnoreCase);
        var confirmed=new Dictionary<string,PackMode>(StringComparer.OrdinalIgnoreCase);
        var claims=Journal.ReadPath(lib.Journal,notes);
        int cluster=Storage.Cluster(lib.Game),missed=0;
        var list=new List<Candidate>(85000);
        job.Report(new(L.S("Проверяю файлы"),L.S("Подсчёт места на диске"),Total:active.Raw,Unit:ProgressUnit.Scan),true);
        long seen=0;
        int count=0;
        var index=new DirectoryIndex();
        string prefix=lib.Game+Path.DirectorySeparatorChar;
        DriveClass drive=PackPlan.Detect(lib.Game);
        int workers=quiet||drive!=DriveClass.Solid ? 1 : Math.Clamp(Environment.ProcessorCount,1,6);
        const int capacity=512;
        var batch=new (int Slot,string Relative,long Length,Claim? Claim,Claim? Prior)[capacity];
        var output=new (Candidate? File,PackMode? Tried)[capacity];
        var options=new ParallelOptions{MaxDegreeOfParallelism=workers,CancellationToken=job.Token};
        int queued=0,failed=0;
        // Directory enumeration and parallel workers never modify the same list.
        // Keep the input slots in order even when a folder alternates between
        // ordinary files and WOF data, and compact inaccessible slots at the end.
        void Query(int i)
        {
            if((i&15)==0)job.WaitAsync().GetAwaiter().GetResult();
            var (_,rel,length,claim,prior)=batch[i];
            string path=prefix+rel;
            try{
                long disk;PackMode? mode;
                Claim? owner=null;PackMode? tried=null;
                if(claim!=null||prior!=null){
                    try{
                        using var handle=File.OpenHandle(path,FileMode.Open,FileAccess.Read,FileShare.Read);
                        var identity=Storage.EnsureLocation(handle,path);
                        disk=Storage.Round(Storage.Allocated(handle,path),cluster);
                        mode=Storage.Mode(handle,path);
                        if(mode!=null&&claim?.Mode==mode&&identity.Stamp==claim.Id)owner=claim;
                        else if(mode==null&&prior!=null&&identity.Stamp==prior.Id)tried=prior.Mode;
                    }catch(Exception e)when(e is IOException or UnauthorizedAccessException or Win32Exception){
                        // A stale journal record for a file now owned by another
                        // program must never confer ownership or hide pending work.
                        disk=Storage.Round(Storage.Allocated(path),cluster);
                        mode=Storage.Mode(path);
                        if(mode!=null&&claim?.Mode==mode||mode==null&&prior!=null)throw;
                    }
                }else{
                    disk=Storage.Round(Storage.Allocated(path),cluster);
                    mode=disk<length?Storage.Mode(path):null;
                }
                output[i]=(new(rel,length,disk,mode,owner),tried);
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException or Win32Exception){output[i]=default;}
        }
        void Flush()
        {
            if(queued==0)return;
            job.Pace(0);
            if(workers==1||queued<16){
                for(int i=0;i<queued;i++)Query(i);
            }else Parallel.For(0,queued,options,Query);
            for(int i=0;i<queued;i++){
                var (file,tried)=output[i];
                if(file==null){missed++;failed++;continue;}
                seen+=file.Length;
                if(tried!=null)confirmed[file.Relative]=tried.Value;
                list[batch[i].Slot]=file;
            }
            queued=0;
            if(job.Due)job.Report(new(L.S("Проверяю файлы"),L.F($"Проверено ресурсов  ·  {list.Count-failed:N0}"),seen,active.Raw,Files:list.Count-failed,Unit:ProgressUnit.Scan));
        }
        foreach(string relativeRoot in new[]{@"ShooterGame\Content",@"ShooterGame\SeekFreeContent",@"Engine\Content"}){
            string folder=Path.Combine(lib.Game,relativeRoot);
            if(!Directory.Exists(folder))continue;
            PathRules.CheckNoLinks(folder);
            var dirs=new Stack<string>();
            dirs.Push(relativeRoot);
            while(dirs.TryPop(out var relativeDir)){
                job.WaitAsync().GetAwaiter().GetResult();
                job.Pace(0);
                string dir=prefix+relativeDir;
                try{
                    if(File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint)){missed++;continue;}
                    index.Read(dir);
                }catch(Exception e)when(e is IOException or UnauthorizedAccessException or Win32Exception){missed++;continue;}
                bool inMods=relativeDir.EndsWith(@"\Mods",StringComparison.OrdinalIgnoreCase);
                foreach(var entry in index.Items){
                    if((count++&63)==0)job.WaitAsync().GetAwaiter().GetResult();
                    if((entry.Attr&FileAttributes.ReparsePoint)!=0){missed++;continue;}
                    if((entry.Attr&FileAttributes.Directory)!=0){
                        if(PathRules.AllowedFolder(entry.Name,inMods))dirs.Push(Path.Combine(relativeDir,entry.Name));
                        continue;
                    }
                    if(entry.Length<16384)continue;
                    string rel=Path.Combine(relativeDir,entry.Name);
                    if(!PathRules.Eligible(rel,entry.Length))continue;
                    if((entry.Attr&Excluded)!=0){missed++;continue;}
                    Claim? claim=null,prior=null;
                    if(claims.Count!=0)claims.TryGetValue(rel,out claim);
                    if(claim==null&&notes.Count!=0)notes.TryGetValue(rel,out prior);
                    if(entry.Disk!=Storage.Round(entry.Length,cluster)||entry.Tag!=0||claim!=null||prior!=null){
                        batch[queued++]=(list.Count,rel,entry.Length,claim,prior);
                        list.Add(null!);
                        if(queued==capacity)Flush();
                    }else{
                        list.Add(new(rel,entry.Length,entry.Disk,null,null));seen+=entry.Length;
                    }
                    if((list.Count&127)==0 && job.Due)job.Report(new(L.S("Проверяю файлы"),L.F($"Проверено ресурсов  ·  {list.Count-failed-queued:N0}"),seen,active.Raw,Files:list.Count-failed-queued,Unit:ProgressUnit.Scan));
                }
            }
        }
        Flush();
        if(failed!=0)list.RemoveAll(static item=>item==null);
        job.Token.ThrowIfCancellationRequested();
        var scan=new Scan(active,list.AsReadOnly(),missed){NoSavings=confirmed.AsReadOnly(),Cluster=cluster,Drive=drive};
        _=scan.Saved;
        return scan;
    }
    internal static async Task<Outcome> ChangeAsync(Scan scan,PackMode mode,bool restore,Job job,Safety policy,SpaceGoal? goal=null)
    {
        job.Token.ThrowIfCancellationRequested();
        var active=scan.Install;
        var lib=active.Lib;
        PathRules.RequireNtfs(lib.Game);
        SteamFiles.EnsureQuiet(active);
        if(!active.Branch.HasValue)throw new IOException(L.S("Эта ветка не поддерживается."));
        if(scan.IsExpress&&(restore||mode!=PackMode.Fast||!ExpressScope.Valid(scan.MinimumMiB)))
            throw new InvalidOperationException();
        if(goal!=null && (restore || !goal.Valid || goal.Mode!=mode || goal.Floor!=scan.MinimumMiB))
            throw new ArgumentException(nameof(goal));
        long credit=goal?.Credit(scan)??0;
        if(goal!=null && credit>=goal.Requested)
            return new(0,0,0,scan.Used){TargetBytes=goal.Requested,Credited=credit};
        var list=scan.Files.Where(c=>restore?c.Owner!=null:!scan.Handled(c,mode)).ToArray();
        if(list.Length==0)return new(0,0,0,scan.Used){TargetBytes=goal?.Requested,Credited=credit};
        var scope=CompressionScope.Create(scan,restore,mode);
        int cluster=Storage.Cluster(lib.Game);
        var lanes=PackPlan.Select(policy,restore,lib.Game,mode);
        // Prioritise large savings early. Keep small files from one directory together.
        const long batchBoundary=2L<<20;
        var large=list.Where(f=>f.Length>=batchBoundary).OrderByDescending(f=>f.Length).ToArray();
        var small=list.Where(f=>f.Length<batchBoundary).ToArray();
        long smallHead=small.OrderByDescending(f=>f.Length).Take(lanes.Small).Sum(x=>x.Length);
        long available=Storage.Free(lib.Game)-policy.Reserve;
        if(!restore)lanes=lanes.Within(large,smallHead,available);
        long peak=lanes.Required(large,smallHead);
        if(!restore&&available<peak){
            lanes=new(1,1);
            large=PackPlan.OnTightDisk(list,available);
            small=[];
            peak=checked(large[0].Length+SingleFile.Padding);
        }
        policy.Check(lib.Game,checked((restore?scan.RestoreNeed:0)+peak));
        job.Token.ThrowIfCancellationRequested();
        using var journal=new Journal(lib);
        long done=0,saved=0;
        int changed=0,skipped=0,processed=0;
        string? warning=null;
        string title=restore?L.S("Снимаю сжатие"):L.S("Сжимаю файлы · ")+(scan.IsExpress?L.S("Экспресс"):mode.Label());
        long last=0;
        var checkGate=new object();
        Meter Progress(string detail,long bytes,long gained,int count) => goal==null
            ? scope.Update(title,detail,bytes,gained,count) : goal.Progress(L.S("Цель сжатия"),detail,credit,gained,count);
        job.Report(Progress(L.S("Проверка места и файлов"),0,0,0),true);
        async ValueTask Work(Candidate record,CancellationToken ct)
        {
            await job.WaitAsync(ct);
            if(goal!=null && Interlocked.Read(ref saved)+credit>=goal.Requested)return;
            await job.PaceAsync(record.Length,ct);
            if(goal!=null && Interlocked.Read(ref saved)+credit>=goal.Requested)return;
            lock(checkGate){
                if(Environment.TickCount64-last>1700){SteamFiles.EnsureQuiet(active);last=Environment.TickCount64;}
            }
            string path=PathRules.FileUnder(lib.Game,record.Relative);
            try{
                var result=SingleFile.Apply(path,record.Relative,mode,restore,journal,record.Owner,policy,cluster,ct,expectedSize:record.Length);
                if(result.Changed)Interlocked.Increment(ref changed);
                Interlocked.Add(ref saved,result.Saved);
            }
            catch(Exception e)when(e is UnauthorizedAccessException or Win32Exception or FileNotFoundException ||
                e is IOException io && (io.HResult&0xFFFF) is 32 or 33){
                Interlocked.CompareExchange(ref warning,Path.GetFileName(record.Relative)+" — "+e.Message,null);
                if(Interlocked.Increment(ref skipped)>50 && Volatile.Read(ref changed)==0)
                    throw new IOException(L.S("Windows не даёт изменить файлы. ")+warning);
            }
            int n=Interlocked.Increment(ref processed);
            long ready=Interlocked.Add(ref done,record.Length);
            if(job.Due)job.Report(Progress(Path.GetFileName(record.Relative),ready,Interlocked.Read(ref saved),n));
        }
        async Task RunBatch(Candidate[] files,int parallel)
        {
            if(files.Length==0)return;
            if(goal==null){
                await Parallel.ForEachAsync(files,new ParallelOptions{MaxDegreeOfParallelism=parallel,CancellationToken=job.Token},Work);
                return;
            }
            // Near the target, finish one file at a time. Never cancel an in-flight file.
            for(int i=0;i<files.Length;){
                long left=goal.Requested-credit-saved;
                if(left<=0)return;
                int count=1;
                long upper=files[i].Length;
                while(count<parallel && i+count<files.Length && upper+files[i+count].Length<=left)
                    upper+=files[i+count++].Length;
                if(count==1)await Work(files[i],job.Token);
                else await Parallel.ForEachAsync(files.AsMemory(i,count).ToArray(),
                    new ParallelOptions{MaxDegreeOfParallelism=parallel,CancellationToken=job.Token},Work);
                i+=count;
            }
        }
        await RunBatch(large,lanes.Large);
        await RunBatch(small,lanes.Small);
        job.Report(Progress(L.S("Готово"),done,saved,processed),true);
        return new(changed,skipped+scan.Inaccessible,saved,scan.Used-saved,warning){
            AttemptedBytes=done,AttemptedCount=processed,TargetBytes=goal?.Requested,Credited=credit
        };
    }
}
