using SteamKit2;
namespace ArkLite;

internal sealed record Payload(uint Depot,string Name,long Length,byte[] Digest,DepotManifest.ChunkData[] Chunks);
internal sealed record TransferPlan(Selection Selection,uint Build,Published[] Depots,Payload[] Files,string[] Dirs)
{
    internal long Logical=>Files.Sum(f=>f.Length);
    internal long OnWire=>Depots.Sum(d=>d.Network);
    internal long Biggest=>Files.Max(f=>f.Length);
    internal long Expect=>Depots.Sum(p=>p.Pack.Estimate(Selection.Branch,Selection.Mode,p.Size));
    internal static TransferPlan BuildPlan(Selection sel,ReleaseInfo release,Entitlement[] depots)
    {
        sel.Validate();
        if(release.App!=sel.App||release.Build==0||depots.Length!=sel.Depots.Length||!release.Depots.SequenceEqual(depots.Select(d=>d.Source))
            ||!sel.Items.SequenceEqual(depots.Select(x=>x.Source.Pack)))
            throw new InvalidDataException(L.S("Состав пакетов Steam изменился."));
        var files=new Dictionary<string,Payload>(StringComparer.OrdinalIgnoreCase);
        var directories=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var actual=new List<Published>();
        foreach(var d in depots){
            var m=d.Manifest;
            if(m.DepotID!=d.Source.Pack.Depot||m.FilenamesEncrypted||m.ManifestGID!=d.Source.Gid ||
                m.Files==null||!m.Files.Any()||d.Source.Branch!=sel.Branch.Id())throw new InvalidDataException(L.S("Сбой проверки списка файлов."));
            long size=0;
            foreach(var entry in m.Files) {
                if(entry.Flags.HasFlag(EDepotFileFlag.Symlink)||!string.IsNullOrEmpty(entry.LinkTarget))throw new InvalidDataException(L.S("Ссылки в пакете не поддерживаются."));
                var name=entry.FileName.Replace('/','\\');
                PathRules.CheckRelative(name);
                if(name.StartsWith(@"ShooterGame\Saved\",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException(L.S("Обнаружены сохранения в составе игры."));
                if(entry.Flags.HasFlag(EDepotFileFlag.Directory)){directories.Add(name);continue;}
                var length=checked((long)entry.TotalSize);
                if(entry.FileHash is not {Length:20})throw new InvalidDataException(L.S("Отсутствует контрольная сумма Steam."));
                // Steam usually sends chunks in offset order. Avoid allocating sort
                // keys and a permutation for every large container in that case.
                var parts=entry.Chunks.ToArray();
                for(int i=1;i<parts.Length;i++){
                    if(parts[i-1].Offset<=parts[i].Offset)continue;
                    Array.Sort(parts,static (left,right)=>left.Offset.CompareTo(right.Offset));
                    break;
                }
                long pos=0;
                foreach(var part in parts){
                    if(part.Offset!=(ulong)pos||part.ChunkID is not {Length:20}||part.UncompressedLength is 0 or >16777216)
                        throw new InvalidDataException(L.S("В списке Steam обнаружен разрыв или некорректный блок."));
                    pos=checked(pos+part.UncompressedLength);
                }
                if(pos!=length)throw new InvalidDataException(L.S("Суммарная длина блоков Steam неверна."));
                size+=length;
                var payload=new Payload(m.DepotID,name,length,entry.FileHash,parts);
                if(files.TryGetValue(name,out var other)&&!entry.FileHash.SequenceEqual(other.Digest))
                    throw new InvalidDataException(L.S("Два дополнения содержат конфликтующие файлы."));
                files[name]=payload;
            }
            if(size!=checked((long)m.TotalUncompressedSize)||(d.Source.Size>0&&d.Source.Size!=size))
                throw new InvalidDataException(L.S("Размер пакета не совпадает со списком Steam."));
            actual.Add(d.Source with{Size=size,Network=(long)m.TotalCompressedSize});
        }
        if(!files.ContainsKey(sel.Ascended?AsaCatalog.Exe:Catalog.Exe)||!files.Values.Any(f=>f.Name.StartsWith(@"ShooterGame\Content\",StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException(L.S("В базовом наборе нет клиента ARK для Windows."));
        if(directories.Overlaps(files.Keys))throw new InvalidDataException(L.S("Совпадают имена папок и файлов."));
        return new(sel,release.Build,actual.ToArray(),files.Values.OrderByDescending(f=>f.Length).ToArray(),directories.ToArray());
    }
    internal string Key => (Selection.Ascended?"ASA2399830|":"")+$"ARKLite1|{Selection.Branch.Id()}|{Selection.Mode.Algo()}|{Build}|"+
        string.Join(',',Depots.Select(d=>$"{d.Pack.Depot}:{d.Gid}"));
}
internal sealed record TransferRecord(string Key,string Branch,string Mode,uint[] Depots)
{
    internal static TransferRecord? Existing(Library lib)
    {
        PathRules.CheckNoLinks(lib.Recipe);
        if(!File.Exists(lib.Recipe))return null;
        if(new FileInfo(lib.Recipe).Length>16384)throw new InvalidDataException(L.S("Журнал загрузки повреждён."));
        return JsonSerializer.Deserialize<TransferRecord>(File.ReadAllText(lib.Recipe))??throw new InvalidDataException(L.S("Не удалось прочитать параметры загрузки."));
    }
    internal static void Begin(Library lib,TransferPlan plan)
    {
        if(lib.AppId!=plan.Selection.App)throw new InvalidDataException(L.S("Состав пакетов Steam изменился."));
        lib.ReadyForNew();
        var previous=Existing(lib);
        if(previous!=null){
            if(previous.Key!=plan.Key)
                throw new IOException(L.S("В этой библиотеке начата другая загрузка. Выбери прежнюю ветку, карты и режим. Если Steam обновил сборку, выбери другую чистую библиотеку."));
        }else{
            if(Directory.Exists(lib.Stage)||Directory.Exists(lib.Parts)||File.Exists(lib.Stage)||File.Exists(lib.Parts))
                throw new IOException(L.S("Обнаружена незнакомая временная папка ARK Lite. Выбери другую библиотеку."));
            Directory.CreateDirectory(lib.Work);
            string fresh=Path.Combine(lib.Work,Guid.NewGuid().ToString("N")+".tmp");
            var item=new TransferRecord(plan.Key,plan.Selection.Branch.Id(),plan.Selection.Mode.Algo(),plan.Selection.Depots);
            using(var file=new FileStream(fresh,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                JsonSerializer.Serialize(file,item);file.Flush(true);
            }
            File.Move(fresh,lib.Recipe);
        }
        PathRules.CheckNoLinks(lib.Stage);PathRules.CheckNoLinks(lib.Parts);
        Directory.CreateDirectory(lib.Stage);Directory.CreateDirectory(lib.Parts);
    }
}
internal static class Handover
{
    // Generate metadata only for a new, fully authenticated and verified installation.
    // Never edit existing Steam preferences, appmanifests or user libraries.
    internal static string Metadata(TransferPlan plan,ulong owner)
    {
        plan.Selection.Validate();
        if(owner==0 || plan.Build==0 || plan.Depots.Any(p=>p.Gid==0))throw new InvalidDataException(L.S("Нет сведений о владельце или сборке."));
        var sb=new StringBuilder();
        int indent=0;
        void Row(string s)=>sb.Append('\t',indent).Append(s).Append("\r\n");
        void Begin(string name){Row($"\"{name}\"");Row("{");indent++;}
        void End(){indent--;Row("}");}
        void Value(string name,object value)=>Row($"\"{name}\"\t\t\"{Convert.ToString(value,CultureInfo.InvariantCulture)}\"");
        Begin("AppState");
        bool asa=plan.Selection.Ascended;
        Value("appid",plan.Selection.App);Value("universe",1);Value("name",asa?"ARK: Survival Ascended":"ARK: Survival Evolved");
        Value("StateFlags",4); Value("installdir",asa?AsaInstall.Folder:"ARK");Value("LastUpdated",DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        Value("LastPlayed",0);Value("SizeOnDisk",plan.Logical);Value("StagingSize",0);
        Value("buildid",plan.Build);Value("LastOwner",owner);Value("DownloadType",1);Value("UpdateResult",0);
        Value("BytesToDownload",plan.OnWire);Value("BytesDownloaded",plan.OnWire);
        Value("BytesToStage",plan.Logical);Value("BytesStaged",plan.Logical);Value("TargetBuildID",plan.Build);
        Value("AutoUpdateBehavior",0);Value("AllowOtherDownloadsWhileRunning",0);Value("ScheduledAutoUpdate",0);
        Begin("InstalledDepots");
        foreach(var d in plan.Depots.OrderBy(x=>x.Pack.Depot)){
            Begin(d.Pack.Depot.ToString(CultureInfo.InvariantCulture));
            Value("manifest",d.Gid);Value("size",d.Size);if(d.Pack.Dlc>0)Value("dlcappid",d.Pack.Dlc);End();
        }
        End();
        Begin("SharedDepots");
        foreach(var id in asa?new[]{"228989","228990"}:new[]{"228983","228984","228985","228990"})Value(id,228980);
        End();
        foreach(var name in new[]{"UserConfig","MountedConfig"}){
            Begin(name);Value("language",asa?"english":"russian");
            if(plan.Selection.Branch==Branch.PreAquatica)Value("BetaKey","preaquatica");
            var off=(asa?AsaCatalog.Packs:Catalog.Packs).Where(p=>p.Dlc!=0&&!plan.Selection.Depots.Contains(p.Depot)).Select(p=>p.Dlc);
            if(!asa)off=off.Append(508150u);
            Value("DisabledDLC",string.Join(",",off));End();
        }
        End();return sb.ToString();
    }
    internal static void Publish(Library lib,TransferPlan plan,ulong owner,Dictionary<string,FileIdentity> receipts,Job job,Action ensureSteamClosed,Action? moved=null)
    {
        ensureSteamClosed();
        lib.ReadyForNew();
        if(lib.AppId!=plan.Selection.App||TransferRecord.Existing(lib)?.Key!=plan.Key||receipts.Count!=plan.Files.Length)
            throw new IOException(L.S("Установка пока не завершена."));
        PathRules.CheckNoLinks(lib.Stage);
        var dirs=new Stack<DirectoryInfo>();dirs.Push(new DirectoryInfo(lib.Stage));
        int count=0;
        var expected=plan.Files.ToDictionary(x=>x.Name,StringComparer.OrdinalIgnoreCase);
        while(dirs.TryPop(out var folder)){
            job.WaitAsync().GetAwaiter().GetResult();
            foreach(var item in folder.GetFileSystemInfos()){
                if(item.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new InvalidDataException(L.S("В папке установки появилась ссылка."));
                if(item is DirectoryInfo sub){dirs.Push(sub);continue;}
                string relative=Path.GetRelativePath(lib.Stage,item.FullName);
                if(!expected.TryGetValue(relative,out var payload) || !receipts.TryGetValue(relative,out var stamp))
                    throw new IOException(L.S("В папке загрузки найден посторонний файл. Перенос остановлен."));
                using var file=SingleFile.OpenStable(item.FullName);
                var id=Storage.Identify(file.SafeFileHandle);
                if(id!=stamp||id.Size!=payload.Length)throw new InvalidDataException(L.S("Готовый файл изменился. Повтори проверку."));
                count++;
                if((count&63)==0&&job.Due)job.Report(new(L.S("Проверяю установку"),Path.GetFileName(relative),count,plan.Files.Length,Unit:ProgressUnit.Files));
            }
        }
        if(count!=expected.Count)throw new IOException(L.S("Есть недостающие файлы. Возобнови установку."));
        job.Token.ThrowIfCancellationRequested();
        if(plan.Selection.Ascended){
            AsaReceipt.Save(lib,plan);
            // A local index is optional. A new depot layout must not prevent a verified fresh install.
            try{Delta.PatchIndex.SaveCurrent(lib,plan);}
            catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or Win32Exception){}
        }
        var transferId=Guid.NewGuid();
        var temp=Path.Combine(lib.Work,transferId.ToString("N")+".acf.tmp");
        var record=Encoding.UTF8.GetBytes(Metadata(plan,owner));
        using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            stream.Write(record);stream.Flush(true);
        }
        ensureSteamClosed();
        lib.ReadyForNew();
        var common=Path.Combine(lib.Apps,"common");
        Directory.CreateDirectory(common);
        PathRules.CheckNoLinks(common);PathRules.CheckNoLinks(lib.Stage);
        job.Token.ThrowIfCancellationRequested();
        if(lib.IsAsa){
            AsaDelivery.Commit(lib,transferId,plan,receipts,record,ensureSteamClosed,moved);
            return;
        }
        Directory.Move(lib.Stage,lib.Game);
        try{
            if(File.Exists(lib.Acf))throw new IOException(L.S("Steam начал установку ARK."));
            File.Move(temp,lib.Acf,false);
        }catch{
            // This same process has just moved this directory. Roll back only if Steam has not acquired it.
            if(!File.Exists(lib.Acf)&&!Directory.Exists(lib.Stage)&&Directory.Exists(lib.Game)) {
                PathRules.CheckNoLinks(lib.Game);PathRules.CheckNoLinks(lib.Work);
                Directory.Move(lib.Game,lib.Stage);
            }
            throw;
        }
        try{File.Move(lib.Recipe,Path.Combine(lib.Work,"completed-"+Guid.NewGuid().ToString("N")+".json"));}catch(IOException){}
    }
}
