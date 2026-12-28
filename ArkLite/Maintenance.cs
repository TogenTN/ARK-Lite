namespace ArkLite;
internal record Candidate(string Relative,long Length,long Disk,PackMode? Packed,Claim? Owner);
internal sealed record Scan(Installed Install,List<Candidate> Files,int Inaccessible)
{
    internal Dictionary<string,PackMode> NoSavings {get;init;}=new(StringComparer.OrdinalIgnoreCase);
    internal bool Handled(Candidate f,PackMode mode)=>f.Packed!=null||
        NoSavings.TryGetValue(f.Relative,out var attempted)&&attempted==SmartPack.For(mode,f.Relative,f.Length);
    internal long Remaining(PackMode mode)=>Files.Where(f=>!Handled(f,mode)).Sum(f=>f.Length);
    internal long Processed(PackMode mode)=>Files.Where(f=>Handled(f,mode)).Sum(f=>f.Length);
    internal int MinimumMiB {get;init;}
    internal bool IsExpress=>MinimumMiB>0;
    internal long OutsideSaved {get;init;}
    internal long Deferred {get;init;}
    internal int DeferredCount {get;init;}
    internal int Cluster {get;init;}=4096;
    internal DriveClass Drive {get;init;}
    internal long SavedBy(Candidate f)=>Math.Max(0,Storage.Round(f.Length,Cluster)-f.Disk);
    internal long Saved=>OutsideSaved+Files.Sum(SavedBy);
    internal long Used=>Math.Max(0,Install.Raw-Saved);
    internal int Owned=>Files.Count(x=>x.Owner!=null);
    internal long RestoreNeed=>Files.Where(x=>x.Owner!=null).Sum(SavedBy);
    internal long PackedBytes=>Files.Where(x=>x.Packed!=null).Sum(x=>x.Length);
    internal long ToPack=>Files.Where(x=>x.Packed==null).Sum(x=>x.Length);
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
        if(restore)return new(0,scan.Files.Where(f=>f.Owner!=null).Sum(f=>f.Length),0,scan.Owned,0);
        long packed=scan.Processed(mode);
        return new(packed,packed+scan.Remaining(mode),scan.Files.Count(f=>scan.Handled(f,mode)),scan.Files.Count,
            scan.Files.Where(f=>f.Packed!=null).Sum(scan.SavedBy));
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
        if(!active.Complete||!active.Branch.HasValue)throw new IOException(L.S("Сначала заверши установку поддерживаемой версии в Steam."));
        var lib=active.Lib;
        PathRules.RequireNtfs(lib.Game);
        var notes=new Dictionary<string,Claim>(StringComparer.OrdinalIgnoreCase);
        var confirmed=new Dictionary<string,PackMode>(StringComparer.OrdinalIgnoreCase);
        var claims=Journal.ReadPath(lib.Journal,notes);
        int cluster=Storage.Cluster(lib.Game),missed=0;
        var list=new List<Candidate>(85000);
        job.Report(new(L.S("Проверяю файлы"),L.S("Подсчёт места на диске")),true);
        long seen=0;
        int count=0;
        var index=new DirectoryIndex();
        string prefix=lib.Game+Path.DirectorySeparatorChar;
        DriveClass drive=PackPlan.Detect(lib.Game);
        int workers=quiet||drive!=DriveClass.Solid ? 1 : Math.Clamp(Environment.ProcessorCount,1,6);
        var batch=new List<(string Relative,DirectoryIndex.Item Entry)>(512);
        // Normal, untracked files use directory metadata only. Bound the number of
        // outstanding WOF queries on SSDs, while preserving scan order and the stable
        // handle check for every file before it can be claimed or restored.
        void Flush()
        {
            if(batch.Count==0)return;
            var output=new (Candidate? File,PackMode? Tried)[batch.Count];
            void Query(int i)
            {
                if((i&15)==0)job.WaitAsync().GetAwaiter().GetResult();
                var (rel,entry)=batch[i];
                string path=prefix+rel;
                try{
                    bool recorded=claims.TryGetValue(rel,out var claim);
                    bool noted=notes.TryGetValue(rel,out var prior);
                    long disk=Storage.Round(Storage.Allocated(path),cluster);
                    PackMode? mode=disk<entry.Length||recorded||noted ? Storage.Mode(path) : null;
                    Claim? owner=null;PackMode? tried=null;
                    if(mode!=null && claim?.Mode==mode){
                        using var stable=SingleFile.OpenStable(path,out var identity);
                        if(identity.Stamp==claim.Id)owner=claim;
                    }else if(mode==null && prior!=null){
                        using var stable=SingleFile.OpenStable(path,out var identity);
                        if(identity.Stamp==prior.Id && Storage.Mode(path)==null)tried=prior.Mode;
                    }
                    output[i]=(new(rel,entry.Length,disk,mode,owner),tried);
                }catch(Exception e)when(e is IOException or UnauthorizedAccessException or Win32Exception){}
            }
            if(workers==1||batch.Count<16){
                for(int i=0;i<batch.Count;i++)Query(i);
            }else Parallel.For(0,batch.Count,new ParallelOptions{
                MaxDegreeOfParallelism=workers,CancellationToken=job.Token},Query);
            foreach(var (file,tried) in output){
                if(file==null){missed++;continue;}
                if(tried!=null)confirmed[file.Relative]=tried.Value;
                list.Add(file);
            }
            batch.Clear();
            if(job.Due)job.Report(new(L.S("Проверяю файлы"),L.F($"Проверено ресурсов  ·  {list.Count:N0}"),seen,active.Raw,Files:list.Count,Unit:ProgressUnit.Scan));
        }
        foreach(string relativeRoot in new[]{@"ShooterGame\Content",@"ShooterGame\SeekFreeContent",@"Engine\Content"}){
            string folder=Path.Combine(lib.Game,relativeRoot);
            if(!Directory.Exists(folder))continue;
            PathRules.CheckNoLinks(folder);
            var dirs=new Stack<string>();
            dirs.Push(relativeRoot);
            while(dirs.TryPop(out var relativeDir)){
                job.WaitAsync().GetAwaiter().GetResult();
                string dir=prefix+relativeDir;
                try{
                    if(File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint)){missed++;continue;}
                    if(!index.List(dir)){
                        // Some filesystems and filters do not return directory allocation data.
                        index.Items.Clear();
                        foreach(var data in new DirectoryInfo(dir).EnumerateFileSystemInfos()){
                            long length=data is FileInfo fi?fi.Length:0;
                            index.Items.Add(new(data.Name,data.Attributes,length,-1,0,0,0));
                        }
                    }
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
                    seen+=entry.Length;
                    if((entry.Attr&Excluded)!=0){missed++;continue;}
                    if(entry.Disk!=Storage.Round(entry.Length,cluster)||entry.Tag!=0||claims.ContainsKey(rel)||notes.ContainsKey(rel)){
                        batch.Add((rel,entry));
                        if(batch.Count==512)Flush();
                    }else{
                        if(batch.Count>0)Flush();
                        list.Add(new(rel,entry.Length,entry.Disk,null,null));
                    }
                    if((list.Count&127)==0 && job.Due)job.Report(new(L.S("Проверяю файлы"),L.F($"Проверено ресурсов  ·  {list.Count:N0}"),seen,active.Raw,Files:list.Count,Unit:ProgressUnit.Scan));
                }
            }
        }
        Flush();
        return new(active,list,missed){NoSavings=confirmed,Cluster=cluster,Drive=drive};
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
        var lanes=PackPlan.Select(policy,restore,lib.Game);
        // Prioritise large savings early. Keep small files from one directory together.
        const long batchBoundary=2L<<20;
        var large=list.Where(f=>f.Length>=batchBoundary).OrderByDescending(f=>f.Length).ToArray();
        var small=list.Where(f=>f.Length<batchBoundary).ToArray();
        long largeHead=large.Take(lanes.Large).Sum(x=>x.Length);
        long smallHead=small.OrderByDescending(f=>f.Length).Take(lanes.Small).Sum(x=>x.Length);
        policy.Check(lib.Game,(restore?scan.RestoreNeed:0)+Math.Max(largeHead,smallHead)+32L*1024*1024);
        job.Token.ThrowIfCancellationRequested();
        using var journal=new Journal(lib);
        long done=0,saved=0;
        int changed=0,skipped=0,processed=0;
        string? warning=null;
        string title=restore?L.S("Снимаю сжатие"):scan.IsExpress?L.F($"Экспресс · от {scan.MinimumMiB} МиБ"):L.S("Сжимаю файлы · ")+mode.Algo();
        long last=0;
        var checkGate=new object();
        Meter Progress(string detail,long bytes,long gained,int count) => goal==null
            ? scope.Update(title,detail,bytes,gained,count) : goal.Progress(L.S("Цель сжатия"),detail,credit,gained,count);
        job.Report(Progress(L.S("Проверка места и файлов"),0,0,0),true);
        async ValueTask Work(Candidate record,CancellationToken ct)
        {
            await job.WaitAsync(ct);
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
