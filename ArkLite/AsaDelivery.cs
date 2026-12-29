using ArkLite.Delta;
namespace ArkLite;

// A fresh install has two distinct NTFS renames. If power is lost after
// payload -> game, keep the already authorized record, the exact directory
// identity and a Windows-user-bound receipt. Never adopt a found game folder.
internal static class AsaDelivery
{
    sealed record Item(string Name,FileIdentity Identity,string Hash);
    sealed record Ticket(Guid Id,string Root,Stamp Folder,string Recipe,Stamp Metadata,string Digest,Item[] Files,Stamp Parts);
    static readonly byte[] Purpose="ARK Lite / ASA fresh installation / 1"u8.ToArray();
    static string Marker(Library lib)=>Path.Combine(lib.Work,"install-handoff-v1.dat");
    static string Metadata(Library lib,Guid id)=>Path.Combine(lib.Work,id.ToString("N")+".acf.tmp");
    static string Completed(Library lib,Guid id)=>Path.Combine(lib.Work,"completed-"+id.ToString("N")+".json");
    static IOException Changed()=>new(L.S("Готовый файл изменился. Повтори проверку."));
    internal static Library? FindPending(IEnumerable<Library> libraries)
    {
        var candidates=libraries.Select(l=>l.For(AsaInstall.Id)).ToArray();
        // An existing registration in any library always takes priority.
        if(candidates.Any(l=>File.Exists(l.Acf)))return null;
        return candidates.FirstOrDefault(Pending);
    }
    internal static bool Pending(Library lib)
    {
        if(!lib.IsAsa||File.Exists(lib.Acf)||!Directory.Exists(lib.Game)||Directory.Exists(lib.Stage))return false;
        PathRules.CheckNoLinks(lib.Game);PathRules.CheckNoLinks(Marker(lib));
        return File.Exists(Marker(lib));
    }
    static Ticket Read(FileStream f,Library lib)
    {
        if(f.Length is <32 or >(32<<20))throw Changed();
        var bytes=new byte[(int)f.Length];f.ReadExactly(bytes);
        try{
            var raw=ProtectedData.Unprotect(bytes,Purpose,DataProtectionScope.CurrentUser);
            var t=JsonSerializer.Deserialize<Ticket>(raw)??throw Changed();
            if(t.Id==Guid.Empty||!StringComparer.OrdinalIgnoreCase.Equals(t.Root,lib.Root)||
                t.Files is not {Length:>0 and <=150000}||!t.Files.Any(x=>x.Name==AsaCatalog.Exe))throw Changed();
            return t;
        }catch(Exception ex)when(ex is CryptographicException or JsonException){throw Changed();}
    }
    static Stamp StampAt(string path)
    {
        using var f=PatchStore.At(path,readOnly:true);
        return PatchStore.Identity(f,path);
    }
    internal static void Commit(Library lib,Guid id,TransferPlan plan,Dictionary<string,FileIdentity> files,
        byte[] record,Action guard,Action? moved)
    {
        if(!lib.IsAsa||!plan.Selection.Ascended||PatchLedger.Pending(lib))throw Changed();
        var ticket=new Ticket(id,lib.Root,DirectoryIndex.FolderIdentity(lib.Stage),PatchLedger.Digest(lib.Recipe),
            StampAt(Metadata(lib,id)),PatchLedger.Hash(record),
            plan.Files.Select(f=>new Item(f.Name,files[f.Name],Convert.ToHexString(f.Digest))).ToArray(),
            DirectoryIndex.FolderIdentity(lib.Parts));
        var marker=Marker(lib);
        bool replace=File.Exists(marker);
        if(replace){
            using var old=PatchStore.At(marker,readOnly:true);
            _=Read(old,lib); // never replace an unrecognized file
        }
        byte[] protectedBytes=ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(ticket),Purpose,DataProtectionScope.CurrentUser);
        if(protectedBytes.Length>32<<20)throw Changed();
        string tmp=Path.Combine(lib.Work,id.ToString("N")+".handoff.tmp");
        using(var output=PatchStore.At(tmp,create:true)){output.Write(protectedBytes);output.Flush(true);}
        File.Move(tmp,marker,replace);
        guard();lib.ReadyForNew();
        if(DirectoryIndex.FolderIdentity(lib.Stage)!=ticket.Folder)throw Changed();
        Directory.Move(lib.Stage,lib.Game);
        moved?.Invoke();
        Finish(lib,guard,null);
    }
    internal static void Resume(Library lib,Job job,Action guard)=>Finish(lib,guard,job);
    static void Finish(Library lib,Action guard,Job? job)
    {
        if(!Pending(lib)||PatchLedger.Pending(lib))throw Changed();
        guard();
        var marker=Marker(lib);
        Stamp markerId;
        Ticket ticket;
        var locks=new List<FileStream>();
        try{
            using var receipt=PatchStore.At(marker);
            markerId=PatchStore.Identity(receipt,marker);
            ticket=Read(receipt,lib);
            string tmp=Metadata(lib,ticket.Id),archived=Completed(lib,ticket.Id);
            void StillOurs(){
                guard();lib.ReadyForNew(true);
                if(!Pending(lib)||DirectoryIndex.FolderIdentity(lib.Game)!=ticket.Folder||
                    StampAt(tmp)!=ticket.Metadata||PatchLedger.Digest(tmp)!=ticket.Digest)throw Changed();
            }
            StillOurs();
            var known=ticket.Files.ToDictionary(x=>x.Name,StringComparer.OrdinalIgnoreCase);
            var todo=new Stack<DirectoryInfo>();todo.Push(new(lib.Game));
            long done=0,total=ticket.Files.Sum(i=>i.Identity.Size),next=0;
            void Check(){
                if(job==null)return;
                job.WaitAsync().GetAwaiter().GetResult();
                if(Environment.TickCount64<next)return;
                guard();next=Environment.TickCount64+1300;
            }
            while(todo.TryPop(out var folder)){
                PathRules.CheckNoLinks(folder.FullName);
                foreach(var info in folder.EnumerateFileSystemInfos()){
                    Check();
                    if(info.Attributes.HasFlag(FileAttributes.ReparsePoint))throw Changed();
                    if(info is DirectoryInfo child){todo.Push(child);continue;}
                    string relative=Path.GetRelativePath(lib.Game,info.FullName);
                    if(!known.Remove(relative,out var item))throw Changed();
                    var file=PatchStore.At(info.FullName,readOnly:true,sequential:job!=null);locks.Add(file);
                    if(Storage.Identify(file.SafeFileHandle)!=item.Identity)throw Changed();
                    if(job!=null){
                        string hash=Bytes.Check(file,file.Length,HashAlgorithmName.SHA1,job.Token,n=>{
                            Check();
                            if(job.Due)job.Report(new(L.S("Проверяю установку"),info.Name,done+n,total,Files:locks.Count));
                        });
                        if(hash!=item.Hash&&!(file.Length==0&&item.Hash==new string('0',40)))throw Changed();
                        done+=file.Length;
                    }
                }
            }
            if(known.Count!=0)throw Changed();
            Check();StillOurs();
            // Move the recipe before the ACF. A second interruption can resume
            // on either side of this rename without a stale recipe blocking updates.
            PathRules.CheckNoLinks(archived);
            if(File.Exists(lib.Recipe)){
                if(PatchLedger.Digest(lib.Recipe)!=ticket.Recipe)throw Changed();
                File.Move(lib.Recipe,archived,false);
            }
            if(PatchLedger.Digest(archived)!=ticket.Recipe)throw Changed();
            StillOurs();
            File.Move(tmp,lib.Acf,false);
        }finally{foreach(var file in locks)file.Dispose();}
        try{
            if(StampAt(marker)==markerId)File.Delete(marker);
            AsaPartial.Retire(lib,ticket.Folder,ticket.Recipe);
            if(Directory.Exists(lib.Parts)&&DirectoryIndex.FolderIdentity(lib.Parts)==ticket.Parts&&
                !Directory.EnumerateFileSystemEntries(lib.Parts).Any())Directory.Delete(lib.Parts,false);
        }catch(Exception ex)when(ex is IOException or InvalidDataException or UnauthorizedAccessException or Win32Exception){}
    }
}
