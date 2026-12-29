using ArkLite.Delta;
using System.Collections.Concurrent;
namespace ArkLite;

// A Steam release can change while an initial download is stopped. Only migrate
// partial files that this Windows user actually observed in these exact staging
// directories, for the same owner and map selection. The game folder stays absent.
internal sealed class AsaPartial:IDisposable
{
    sealed record Part(string Name,string Hash,long Length,Stamp Identity);
    sealed record Receipt(string Root,Stamp Stage,Stamp Parts,ulong Owner,string Key,uint Build,
        string Recipe,Part[] Files,string? Layout=null);
    static readonly byte[] Purpose="ARK Lite / ASA download checkpoints / 1"u8.ToArray();
    readonly Library lib;
    readonly Stamp stage,parts;
    readonly ulong owner;
    readonly TransferPlan plan;
    readonly ConcurrentDictionary<string,Part> known=new(StringComparer.OrdinalIgnoreCase);
    readonly string path;
    string recipe="";
    string? layout;
    Stamp? proof;
    bool dirty;
    static IOException Foreign()=>new(L.S("Временные файлы относятся к другой загрузке или изменились. Выбери исходную библиотеку или другую пустую библиотеку Steam."));
    static Stamp Id(FileIdentity f)=>new(f.Volume,f.Id);
    static string FileName(Library lib,Stamp stamp)=>Path.Combine(lib.Work,$"staged-{stamp.Volume:X8}-{stamp.Index:X16}.dat");
    static string IndexName(string file,string id)
    {
        if(id.Length!=64||!id.All(char.IsAsciiHexDigitUpper))throw Foreign();
        return file+"."+id+".index";
    }
    internal static string PartialName(string name,string digest)=>Convert.ToHexString(
        SHA256.HashData(Encoding.UTF8.GetBytes(name+":"+digest)))+".part";
    internal AsaPartial(Library library,TransferPlan current,ulong account,Job job,Action? guard)
    {
        lib=library;owner=account;plan=current;
        if(owner==0||!lib.IsAsa||!plan.Selection.Ascended||PatchLedger.Pending(lib))throw Foreign();
        guard?.Invoke();lib.ReadyForNew();
        var old=TransferRecord.Existing(lib);
        bool newer=old!=null&&old.Key!=plan.Key;
        if(!newer)TransferRecord.Begin(lib,plan);
        stage=DirectoryIndex.FolderIdentity(lib.Stage);
        parts=DirectoryIndex.FolderIdentity(lib.Parts);
        path=FileName(lib,stage);PathRules.CheckNoLinks(path);
        recipe=PatchLedger.Digest(lib.Recipe);
        TransferPlan? previous=null;
        if(File.Exists(path)){
            var saved=Load(path,out var seal);
            proof=seal;
            if(saved.Owner!=owner)throw new IOException(L.S("Подтверди вход с того же аккаунта Steam, на котором установлена Ascended."));
            if(saved.Root!=lib.Root||saved.Stage!=stage||saved.Parts!=parts)throw Foreign();
            if(saved.Layout!=null&&File.Exists(IndexName(path,saved.Layout))){
                previous=PatchIndex.Read(IndexName(path,saved.Layout),saved.Layout);
                if(previous.Key!=saved.Key)throw Foreign();
                layout=saved.Layout;
            }
            if(newer){
                if(old==null||saved.Key!=old.Key||saved.Recipe!=recipe||saved.Build>plan.Build||
                    old.Branch!=plan.Selection.Branch.Id()||old.Mode!=plan.Selection.Mode.Algo()||
                    !old.Depots.Order().SequenceEqual(plan.Selection.Depots.Order()))throw Foreign();
                SwitchBuild(saved,job,guard,previous);
            }else if(saved.Key==plan.Key&&saved.Recipe==recipe){
                foreach(var file in saved.Files)known[file.Name]=file;
            }
        }else if(newer)throw Foreign();
        string? priorLayout=layout;
        if(previous?.Key!=plan.Key){
            // Keep the old authenticated index readable through the entire switch,
            // including the gap between the recipe rename and the new checkpoint.
            layout=PatchIndex.Id(plan);
            string index=IndexName(path,layout);PathRules.CheckNoLinks(index);
            if(File.Exists(index))_=PatchIndex.Read(index,layout);
            else{
                string temp=Path.Combine(lib.Work,Guid.NewGuid().ToString("N")+".index.tmp");
                if(PatchIndex.Save(temp,plan)!=layout)throw Foreign();
                File.Move(temp,index,false);
            }
        }
        dirty=true;Save();
        if(priorLayout!=null&&layout!=priorLayout)RetireIndex(path,priorLayout);
    }
    static Receipt Load(string path,out Stamp identity)
    {
        using var f=PatchStore.At(path,readOnly:true);
        identity=PatchStore.Identity(f,path);
        if(f.Length is <32 or >(32<<20))throw Foreign();
        var bytes=new byte[(int)f.Length];f.ReadExactly(bytes);
        try{
            var value=JsonSerializer.Deserialize<Receipt>(ProtectedData.Unprotect(bytes,Purpose,DataProtectionScope.CurrentUser));
            if(value?.Files is not {Length:<=150000})throw Foreign();
            return value;
        }catch(Exception e)when(e is CryptographicException or JsonException){throw Foreign();}
    }
    static void RetireIndex(string file,string id)
    {
        string index=IndexName(file,id);
        if(!File.Exists(index))return;
        _=PatchIndex.Read(index,id);
        File.Delete(index);
    }
    internal static void Retire(Library lib,Stamp folder,string recipe)
    {
        var file=FileName(lib,folder);
        if(!File.Exists(file))return;
        var saved=Load(file,out var identity);
        if(saved.Root!=lib.Root||saved.Stage!=folder||saved.Recipe!=recipe)return;
        if(saved.Layout!=null)RetireIndex(file,saved.Layout);
        using(var owned=PatchStore.At(file,identity,readOnly:true)){}
        File.Delete(file);
    }
    void Guard()
    {
        lib.ReadyForNew();
        if(DirectoryIndex.FolderIdentity(lib.Stage)!=stage||DirectoryIndex.FolderIdentity(lib.Parts)!=parts||
            PatchLedger.Digest(lib.Recipe)!=recipe)throw Foreign();
        if(proof!=null){using var f=PatchStore.At(path,proof,readOnly:true);}
    }
    void Save()
    {
        if(!dirty)return;
        Guard();
        var snapshot=new Receipt(lib.Root,stage,parts,owner,plan.Key,plan.Build,recipe,known.Values.ToArray(),layout);
        var data=ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(snapshot),Purpose,DataProtectionScope.CurrentUser);
        if(data.Length>32<<20)throw Foreign();
        LocalStore.Write(path,data,proof!=null);
        using var f=PatchStore.At(path,readOnly:true);proof=PatchStore.Identity(f,path);
        dirty=false;
    }
    internal void See(Payload file,FileIdentity identity)
    {
        var item=new Part(file.Name,Convert.ToHexString(file.Digest),file.Length,Id(identity));
        lock(known){
            if(known.GetValueOrDefault(file.Name)==item)return;
            known[file.Name]=item;dirty=true;
            // Persist ownership before the first write to each new part. This
            // also covers termination without a normal cancellation callback.
            Save();
        }
    }
    public void Dispose(){lock(known)Save();}
    static HashSet<string> Inventory(string folder)
    {
        var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var stack=new Stack<DirectoryInfo>();stack.Push(new(folder));
        int count=0;
        while(stack.TryPop(out var here)){
            PathRules.CheckNoLinks(here.FullName);
            foreach(var entry in here.EnumerateFileSystemInfos()){
                if(++count>250000||entry.Attributes.HasFlag(FileAttributes.ReparsePoint))throw Foreign();
                if(entry is DirectoryInfo child)stack.Push(child);
                else if(!paths.Add(entry.FullName))throw Foreign();
            }
        }
        return paths;
    }
    void SwitchBuild(Receipt prior,Job job,Action? guard,TransferPlan? previous)
    {
        Guard();
        var targets=plan.Files.ToDictionary(f=>f.Name,StringComparer.OrdinalIgnoreCase);
        var sources=previous?.Files.ToDictionary(f=>f.Name,StringComparer.OrdinalIgnoreCase);
        var inventory=Inventory(lib.Stage);inventory.UnionWith(Inventory(lib.Parts));
        var work=new List<(Part Old,Payload New,string Source,string Target)>();
        string title=L.S("Сверяю загрузку с новой версией");
        job.Report(new(title,L.S("Сравниваю обновления Steam")),true);
        long nextCheck=0;
        void Wait(){
            job.WaitAsync().GetAwaiter().GetResult();
            if(Environment.TickCount64<nextCheck)return;
            guard?.Invoke();Guard();nextCheck=Environment.TickCount64+1500;
        }
        foreach(var item in prior.Files){
            Wait();
            PathRules.CheckRelative(item.Name);
            if(!targets.TryGetValue(item.Name,out var file)||item.Name!=file.Name)throw Foreign();
            string full=PathRules.FileUnder(lib.Stage,item.Name),before=Path.Combine(lib.Parts,PartialName(item.Name,item.Hash));
            string newHash=Convert.ToHexString(file.Digest),after=Path.Combine(lib.Parts,PartialName(file.Name,newHash));
            var paths=new[]{full,before,after}.Distinct(StringComparer.OrdinalIgnoreCase).Where(inventory.Contains).ToArray();
            if(paths.Length==0)continue;
            if(paths.Length!=1||!inventory.Remove(paths[0]))throw Foreign();
            string found=paths[0];
            using var opened=PatchStore.At(found,item.Identity,readOnly:true);
            if(opened.Length>item.Length||found==full&&opened.Length!=item.Length)throw Foreign();
            if(newHash!=item.Hash){
                if(found==full&&Bytes.Check(opened,opened.Length,HashAlgorithmName.SHA1,job.Token,_=>Wait())!=item.Hash)throw Foreign();
                work.Add((item,file,found,after));
            }
            known[file.Name]=new(file.Name,newHash,file.Length,item.Identity);
        }
        if(inventory.Count!=0)throw Foreign();
        // Renames stay inside our scratch area. A stop after a rename is safe:
        // the old receipt still recognizes that file by its original NTFS ID.
        foreach(var (old,file,source,dest) in work){
            Wait();
            job.Report(new(title,Path.GetFileName(file.Name)),true);
            using(var current=PatchStore.At(source,old.Identity,readOnly:true)){}
            if(!StringComparer.OrdinalIgnoreCase.Equals(source,dest))File.Move(source,dest,false);
            using(var part=PatchStore.At(dest,old.Identity,readOnly:true)){
                if(Storage.Mode(dest)!=null){
                    Storage.RequireSpace(lib.Root,part.Length+SingleFile.Padding);
                    Storage.Restore(part.SafeFileHandle);
                }
            }
            using var edit=PatchStore.At(dest,old.Identity);
            if(sources?.GetValueOrDefault(old.Name) is {} priorFile&&Edit.Suitable(priorFile,file)&&
               priorFile.Length==old.Length&&Convert.ToHexString(priorFile.Digest)==old.Hash)
                AsaRelocate.Reuse(edit,priorFile,file,lib,Wait,job);
            if(edit.Length>file.Length){edit.SetLength(file.Length);edit.Flush(true);}
        }
        // Transfer will rehash every candidate block at its new offset. Nothing
        // from a previous version counts towards completion without that check.
        job.Token.ThrowIfCancellationRequested();guard?.Invoke();Guard();
        var selection=plan.Selection;
        LocalStore.Write(lib.Recipe,JsonSerializer.SerializeToUtf8Bytes(
            new TransferRecord(plan.Key,selection.Branch.Id(),selection.Mode.Algo(),selection.Depots)),true);
        recipe=PatchLedger.Digest(lib.Recipe);
        TransferRecord.Begin(lib,plan);
    }
}
