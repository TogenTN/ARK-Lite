namespace ArkLite.Delta;

internal enum PatchPhase { Receiving, Armed, Reversing, Publishing, Complete, Reverted, Returning }
internal enum RecoveryStep { Choose, CheckUpdate, FinishUndo, OnlyUndo }
internal sealed record PatchHeader(Guid Session,string Root,string Acf,string OldIndex,string NewIndex,
    Dictionary<string,long> Windows,string? RollbackRecord=null);
internal sealed record PatchPosition(Guid Session,int Index,PatchPhase Phase,string? FinalHash=null,string? FinalRecord=null);
internal sealed record PatchProof(Guid Session,int Index,Stamp? Original,Stamp? Stage,Stamp? Log,PackMode? Repack=null,bool Sparse=false);

// Three independent levels. An immutable, user-bound receipt identifies the two plans,
// a transaction cursor selects the file, and mirrored checkpoints select the byte range.
// A different machine, unknown files and paths with links are never repair targets.
internal sealed class PatchLedger:IDisposable
{
    const string StartFile="transaction.dat",CursorFile="cursor.dat",Old="previous.bin",Next="next.bin";
    static readonly byte[] Purpose="ARK Lite / ASA local recovery / 1"u8.ToArray();
    internal static string Folder(Library lib)=>Path.Combine(lib.For(AsaInstall.Id).Work,"update-v1");
    internal static bool Pending(Library lib)
    {
        var folder=Folder(lib);PathRules.CheckNoLinks(folder);
        return Directory.Exists(folder)||File.Exists(folder);
    }
    internal static InvalidDataException Damaged()=>new(L.S("Журнал обновления не совпадает с файлами. Запись остановлена."));
    readonly FileStream lease;
    internal Library Library{get;}
    internal PatchSet Plan{get;}
    internal PatchHeader Header{get;}
    internal PatchPosition Position{get;private set;}
    internal string PathOf(string file)=>Path.Combine(Folder(Library),file);
    internal string Slot(int i,string suffix)=>PathOf(i.ToString("D5",CultureInfo.InvariantCulture)+suffix);
    internal string Target(Edit edit)=>PathRules.FileUnder(Library.Game,edit.Name);
    internal static string Digest(string path)
    {
        using var stream=PatchStore.At(path,readOnly:true);
        if(stream.Length>8<<20)throw Damaged();
        return Convert.ToHexString(SHA256.HashData(stream));
    }
    internal static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
    static T Unseal<T>(FileStream file) where T:class
    {
        if(file.Length is <32 or >(4<<20))throw Damaged();
        file.Position=0;
        byte[] data=new byte[file.Length];file.ReadExactly(data);
        try{
            var raw=ProtectedData.Unprotect(data,Purpose,DataProtectionScope.CurrentUser);
            return JsonSerializer.Deserialize<T>(raw)??throw Damaged();
        }catch(Exception ex)when(ex is CryptographicException or JsonException){throw Damaged();}
    }
    static T Read<T>(string path) where T:class
    {
        using var file=PatchStore.At(path,readOnly:true);
        return Unseal<T>(file);
    }
    static void Write<T>(string path,T item,bool update=false)
    {
        PathRules.CheckNoLinks(path);
        string temp=Path.Combine(Path.GetDirectoryName(path)!,Guid.NewGuid().ToString("N")+".tmp");
        var bytes=ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(item),Purpose,DataProtectionScope.CurrentUser);
        using(var output=PatchStore.At(temp,create:true)){output.Write(bytes);output.Flush(true);}
        File.Move(temp,path,update);
    }
    internal void Record(int index,PatchPhase phase,string? final=null,string? stable=null)
    {
        var next=new PatchPosition(Header.Session,index,phase,final,stable);
        Write(PathOf(CursorFile),next,true);
        Position=next;
    }
    static void CheckRoot(Library lib)
    {
        if(!lib.IsAsa||!Path.IsPathFullyQualified(lib.Root))throw Damaged();
        PathRules.RequireNtfs(lib.Game);PathRules.CheckNoLinks(lib.Work);
        if(!Directory.Exists(lib.Game))throw Damaged();
    }
    internal static PatchLedger Begin(Library lib,PatchSet plan,string acf)
    {
        CheckRoot(lib);
        using var lockMetadata=PatchStore.At(lib.Acf,readOnly:true);
        if(Pending(lib)||File.Exists(lib.Recipe)||Digest(lib.Acf)!=acf)throw Damaged();
        Storage.RequireSpace(lib.Game,plan.Peak);
        var id=Guid.NewGuid();
        var folder=Path.Combine(lib.Work,"preparing-"+id.ToString("N"));
        Directory.CreateDirectory(folder);PathRules.CheckNoLinks(folder);
        var a=PatchIndex.Save(Path.Combine(folder,Old),plan.Before);
        var b=PatchIndex.Save(Path.Combine(folder,Next),plan.After);
        var windows=plan.Changes.Where(e=>e.Delta!=null).ToDictionary(e=>e.Name,e=>e.Expansion);
        var header=new PatchHeader(id,lib.Root,acf,a,b,windows,PatchCommit.RollbackRecord(lib));
        Write(Path.Combine(folder,StartFile),header);
        Write(Path.Combine(folder,CursorFile),new PatchPosition(id,0,PatchPhase.Receiving));
        Directory.Move(folder,Folder(lib));
        return new(lib,plan);
    }
    internal static PatchLedger Open(Library lib)=>new(lib,null);
    // Read only the two small user-bound records for the prompt. Opening a
    // multi-hundred-GB installation's full inventories belongs on a worker.
    internal static RecoveryStep NextStep(Library lib)
    {
        string folder=Folder(lib);
        var header=Read<PatchHeader>(Path.Combine(folder,StartFile));
        var cursor=Read<PatchPosition>(Path.Combine(folder,CursorFile));
        if(header.Session==Guid.Empty||header.Session!=cursor.Session||
           !StringComparer.OrdinalIgnoreCase.Equals(header.Root,lib.Root)||!Enum.IsDefined(cursor.Phase))throw Damaged();
        if(cursor.Phase is PatchPhase.Returning or PatchPhase.Reversing or PatchPhase.Reverted)return RecoveryStep.FinishUndo;
        if(cursor.Phase==PatchPhase.Complete)return RecoveryStep.CheckUpdate;
        string current=Digest(lib.Acf);
        if(current==header.Acf)return RecoveryStep.Choose;
        string stable=PatchCommit.RollbackRecord(lib);
        if(cursor.Phase==PatchPhase.Publishing&&(current==cursor.FinalHash||stable==cursor.FinalRecord))return RecoveryStep.CheckUpdate;
        if(stable==header.RollbackRecord)return RecoveryStep.OnlyUndo;
        throw Damaged();
    }
    PatchLedger(Library lib,PatchSet? known)
    {
        CheckRoot(lib);Library=lib;
        lease=PatchStore.At(PathOf(StartFile));
        try{
            Header=Unseal<PatchHeader>(lease);
            Position=Read<PatchPosition>(PathOf(CursorFile));
            if(Header.Session==Guid.Empty||Header.Session!=Position.Session||
               !StringComparer.OrdinalIgnoreCase.Equals(Header.Root,lib.Root)||!Enum.IsDefined(Position.Phase))
                throw Damaged();
            if(known==null){
                var before=PatchIndex.Read(PathOf(Old),Header.OldIndex);
                var after=PatchIndex.Read(PathOf(Next),Header.NewIndex);
                Plan=PatchSet.Compare(before,after,f=>Header.Windows.TryGetValue(f.Name,out long gap)?
                    checked(f.Length-gap):null,Storage.Cluster(lib.Work));
                if(Plan.Changes.Count(e=>e.Delta!=null)!=Header.Windows.Count)throw Damaged();
            }else Plan=known;
            if(Position.Index<0||Position.Index>Plan.Changes.Length||
                Position.Phase is PatchPhase.Armed or PatchPhase.Reversing&&Position.Index==Plan.Changes.Length||
                Position.Phase is PatchPhase.Publishing or PatchPhase.Complete&&
                    (Position.Index!=Plan.Changes.Length||Position.FinalHash==null))throw Damaged();
        }catch{lease.Dispose();throw;}
    }
    internal PatchProof Proof(int index,bool create=false)
    {
        var path=Slot(index,".id");
        PathRules.CheckNoLinks(path);
        if(!File.Exists(path)&&create){
            var edit=Plan.Changes[index];
            var source=Target(edit);
            PathRules.CheckNoLinks(source);
            Stamp? original=null;
            PackMode? repack=null;
            bool sparse=false;
            if(edit.Old==null){
                if(File.Exists(source)||Directory.Exists(source))throw PatchStore.Changed();
            }else{
                using var f=PatchStore.At(source,readOnly:true);
                if(f.Length!=edit.Old.Length)throw PatchStore.Changed();
                original=PatchStore.Identity(f,source);
                if(edit.Delta==null&&edit.Next is {} next&&AsaWrite.Small(next.Name,next.Length)&&
                   Storage.Mode(source) is {} mode&&Journal.ReadPath(Library.Journal)
                       .TryGetValue(edit.Name,out var prior)&&prior.Mode==mode&&prior.Id==Storage.Identify(f.SafeFileHandle).Stamp)
                    repack=mode;
                if(edit.Delta!=null&&AsaWrite.Large(edit.Name,edit.Old.Length)&&AsaWrite.Large(edit.Name,edit.Next!.Length)&&
                   File.GetAttributes(source).HasFlag(FileAttributes.SparseFile)&&PatchStore.Allocation(f)<f.Length&&
                   Journal.ReadPath(Path.Combine(Library.Work,"sparse-v1.tsv")).GetValueOrDefault(edit.Name)?.Id==
                       Storage.Identify(f.SafeFileHandle).Stamp)sparse=true;
            }
            // Only empty placeholders can exist before their identity record. Avoid
            // deleting even a zero-length file if a previous process died creating it.
            Stamp Reserve(string suffix){
                var slot=Slot(index,suffix);
                using var s=PatchStore.At(slot,create:!File.Exists(slot));
                if(s.Length!=0)throw Damaged();
                return PatchStore.Identity(s,slot);
            }
            var item=new PatchProof(Header.Session,index,original,edit.Next==null?null:Reserve(".data"),
                edit.Delta==null?null:Reserve(".log"),repack,sparse);
            Write(path,item);
        }
        var proof=Read<PatchProof>(path);
        if(proof.Session!=Header.Session||proof.Index!=index)throw Damaged();
        return proof;
    }
    internal PatchStore Store(Edit edit,PatchProof proof)=>new(Target(edit),Slot(proof.Index,".data"),Slot(proof.Index,".log"),
        proof.Original??throw Damaged(),proof.Stage??throw Damaged(),proof.Log??throw Damaged());
    internal void RemoveOwned(string path,Stamp? owned)
    {
        PathRules.CheckNoLinks(path);
        if(!File.Exists(path))return;
        if(!owned.HasValue)throw Damaged();
        using(var f=PatchStore.At(path,owned,readOnly:true)){}
        File.Delete(path);
    }
    internal void Retire(int i)
    {
        string proof=Slot(i,".id");PathRules.CheckNoLinks(proof);
        if(!File.Exists(proof))return;
        var own=Proof(i);
        RemoveOwned(Slot(i,".log"),own.Log);
        RemoveOwned(Slot(i,".data"),own.Stage);
        RemoveOwned(Slot(i,".old"),own.Original);
        File.Delete(proof);
    }
    internal void Finish()
    {
        if(Position.Phase is not (PatchPhase.Complete or PatchPhase.Reverted))throw Damaged();
        // The durable terminal marker precedes cleanup. Interrupted cleanup is idempotent.
        for(int n=0;n<Plan.Changes.Length;n++)Retire(n);
        foreach(var (path,hash) in new[]{(PathOf("original.acf"),Header.Acf),(PathOf("target.acf"),Position.FinalHash)}){
            PathRules.CheckNoLinks(path);
            if(File.Exists(path)&&Digest(path)==hash)File.Delete(path);
        }
        lease.Dispose();
        string done=Path.Combine(Library.Work,"finished-"+Header.Session.ToString("N"));
        Directory.Move(Folder(Library),done);
        foreach(var f in new[]{StartFile,CursorFile,Old,Next}){
            string name=Path.Combine(done,f);
            PathRules.CheckNoLinks(name);
            using(var read=PatchStore.At(name,readOnly:true)){}
            File.Delete(name);
        }
        if(!Directory.EnumerateFileSystemEntries(done).Any())Directory.Delete(done,false);
    }
    public void Dispose()=>lease.Dispose();
}
