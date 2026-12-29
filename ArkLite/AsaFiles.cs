namespace ArkLite;

internal enum AsaAction { Quick,Space,Restore }
internal record AsaItem(string Relative,AsaPackage Package,FileIdentity Stamp,long Disk,PackMode? Mode,bool Large,
    bool Owned,bool Eligible,bool Replaced,int Cluster=1)
{
    internal long Size=>Stamp.Size;
    // The disk counter compares allocated bytes. A Steam depot, in contrast,
    // starts with logical file sizes and does not include final-cluster padding.
    internal long Saved=>Math.Max(0,Storage.Round(Size,Cluster)-Disk);
    internal long LogicalSaving=>Math.Max(0,Size-Disk);
}
internal record AsaList(AsaReport Report,AsaItem[] Files)
{
    internal AsaInstall Game=>Report.Game;
    internal long Saved=>Files.Where(f=>f.Owned).Sum(f=>f.Saved);
    internal AsaItem[] Select(AsaAction action)=>Files.Where(f=>action switch{
        AsaAction.Quick=>f.Eligible&&!f.Large,
        AsaAction.Space=>f.Eligible&&f.Large,
        AsaAction.Restore=>f.Owned,
        _=>false
    }).OrderBy(f=>f.Size).ToArray();
}
internal static class AsaFiles
{
    static string SparseLog(AsaInstall game)=>Path.Combine(Path.GetDirectoryName(game.Log)!,"sparse-v1.tsv");
    internal static AsaList Inspect(AsaReport report,CancellationToken ct)
    {
        var game=report.Game;
        if(!game.Ready)return new(report,[]);
        PathRules.CheckNoLinks(game.Paks);
        var noBenefit=new Dictionary<string,Claim>(StringComparer.OrdinalIgnoreCase);
        var own=Journal.ReadPath(game.Log,noBenefit);
        // A scan of a single large package can take minutes. Remember a zero
        // result until NTFS reports a different file, size, or last write.
        var sparse=Journal.ReadPath(SparseLog(game),noBenefit);
        var entries=report.Packages.ToDictionary(x=>x.Name,StringComparer.OrdinalIgnoreCase);
        var rows=new List<AsaItem>();
        int cluster=Storage.Cluster(game.Root);
        foreach(var file in new DirectoryInfo(game.Paks).EnumerateFiles()){
            ct.ThrowIfCancellationRequested();
            string relative=Path.Combine(AsaInstall.Packages,file.Name);
            bool large=AsaWrite.Large(relative,file.Length);
            if(!large&&!AsaWrite.Small(relative,file.Length))continue;
            bool flagged=file.Attributes.HasFlag(FileAttributes.SparseFile);
            if((file.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Encrypted|FileAttributes.ReadOnly|FileAttributes.Compressed))!=0)continue;
            try{
                using var stream=SingleFile.OpenStable(file.FullName,out var id);
                var mode=Storage.Mode(stream.SafeFileHandle,file.FullName);
                var bytes=Storage.Round(Storage.Allocated(stream.SafeFileHandle,file.FullName),cluster);
                bool verified=entries.TryGetValue(file.Name,out var entry)&&entry.Length==id.Size&&entry.Hash.Length==20;
                var marker=(large?sparse:own).GetValueOrDefault(relative);
                bool owned=marker!=null&&marker.Id==id.Stamp&&(large?
                    flagged&&verified&&mode==null&&bytes<id.Size:mode==marker.Mode);
                bool empty=flagged&&bytes<id.Size;
                bool skip=noBenefit.GetValueOrDefault(relative)?.Id==id.Stamp;
                bool eligible=verified&&mode==null&&!skip&&!empty&&(!large||flagged);
                rows.Add(new(relative,verified?entry!:new(file.Name,id.Size,[]),id,bytes,mode,large,owned,eligible,
                    marker!=null&&!owned&&eligible,cluster));
            }catch(Exception e)when(e is IOException or Win32Exception or UnauthorizedAccessException){ }
        }
        return new(AdjustMapSizes(report,rows),rows.ToArray());
    }
    // Depot sizes describe logical files. Subtract only measured savings attributable to
    // this map. Missing and old receipts have no depot mapping and remain estimates.
    internal static AsaReport AdjustMapSizes(AsaReport report,IEnumerable<AsaItem> files)
    {
        var savings=files.Where(f=>f.Package.Depot!=0&&f.Package.Length==f.Size&&f.LogicalSaving>0)
            .GroupBy(f=>f.Package.Depot).ToDictionary(g=>g.Key,g=>g.Sum(f=>f.LogicalSaving));
        return report with{Parts=report.Parts.Select(p=>p with{AlreadySaved=savings.GetValueOrDefault(p.Depot.Id)}).ToArray()};
    }
    internal static Outcome Apply(AsaList list,AsaAction action,Library[] libraries,Job job,Action? additionalGuard=null)
    {
        var game=list.Game;
        void Idle(){game.CheckIdle(libraries);additionalGuard?.Invoke();}
        var selected=list.Select(action);
        var restore=action==AsaAction.Restore;
        if(selected.Length==0)return new(0,0,0,0);
        job.Token.ThrowIfCancellationRequested();Idle();
        var policy=new Safety(Storage.Reserve,1);
        if(restore)policy.Check(game.Root,selected.Sum(x=>x.Saved)+selected.Max(x=>x.Large?0:x.Size));
        using var log=new Journal(action==AsaAction.Space?SparseLog(game):game.Log);
        using var extra=restore&&selected.Any(x=>x.Large)?new Journal(SparseLog(game)):null;
        int changed=0,cluster=Storage.Cluster(game.Root);
        long saved=0,done=0,total=selected.Sum(x=>x.Large?x.Size*2:x.Size);
        string title=restore?L.S("Снять сжатие"):L.S("Сжатие ARK");
        foreach(var item in selected){
            job.WaitAsync().GetAwaiter().GetResult();
            if(!item.Large)job.Pace(item.Size);
            Idle();
            void Report(long progress)=>job.Report(new("Ascended · "+title,item.Package.Name,done+progress,total,saved,changed),progress==0);
            Report(0);
            var path=PathRules.FileUnder(game.Root,item.Relative);
            PathRules.CheckNoLinks(path);
            if(!string.Equals(Path.GetDirectoryName(path),game.Paks,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(L.S("Недопустимый файл для сжатия."));
            var attrs=File.GetAttributes(path);
            if((attrs&(FileAttributes.Compressed|FileAttributes.Encrypted|FileAttributes.ReadOnly|FileAttributes.ReparsePoint))!=0)
                throw new IOException(L.S("Файл изменился. Повтори анализ."));
            if(item.Large){
                var journal=extra??log;
                var before=Storage.Round(Storage.Allocated(path),cluster);
                if(!AsaWrite.Large(item.Relative,item.Size)||!attrs.HasFlag(FileAttributes.SparseFile)||Storage.Mode(path)!=null||
                    before!=item.Disk||!restore&&before<item.Size)
                    throw new IOException(L.S("Файл изменился. Повтори анализ."));
                if(restore)policy.Check(path,item.Saved+(16L<<20));
                using(var file=new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None,1,FileOptions.SequentialScan)){
                    var stamp=Storage.EnsureLocation(file.SafeFileHandle,path);
                    if(stamp!=item.Stamp)throw new IOException(L.S("Файл изменился. Повтори анализ."));
                    SparseStream.Reclaim(file,item.Package.Hash,restore,job,Report,Idle);
                }
                using var check=SingleFile.OpenStable(path,out var post);
                if(post.Id!=item.Stamp.Id||post.Volume!=item.Stamp.Volume||post.Size!=item.Size)
                    throw new IOException(L.S("Файл изменился. Повтори анализ."));
                long after=Storage.Round(Storage.Allocated(path),cluster);
                if(before!=after){changed++;saved+=before-after;}
                if(!restore&&after>=item.Size)journal.NoSavings(item.Relative,post,PackMode.Fast);
                else journal.Set(item.Relative,post,after<item.Size?PackMode.Fast:null);
                done+=item.Size*2;
            }else{
                var guard=new AsaWrite(path,item.Package,item.Stamp,Idle);
                var claim=item.Owned&&item.Mode is {} mode?new Claim(item.Stamp.Stamp,mode):null;
                var result=SingleFile.Apply(path,item.Relative,PackMode.Fast,restore,log,claim,policy,cluster,job.Token,
                    expectedSize:item.Size,asa:guard);
                if(result.Changed){changed++;saved+=result.Saved;}
                done+=item.Size;
            }
        }
        job.Report(new("Ascended · "+title,L.S("Готово"),total,total,saved,changed),true);
        return new(changed,selected.Length-changed,saved,selected.Sum(x=>x.Disk)-saved);
    }
}
