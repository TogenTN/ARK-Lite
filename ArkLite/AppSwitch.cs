namespace ArkLite;

// The outer download is pinned to GitHub's digest. Keep the digest of its inner
// manifest as well, so even a matching pair of modified EXE + sums is rejected.
internal sealed record VerifiedBundle(string Folder,ReleaseNumber Number,string Manifest)
{
    internal const string App="ArkLite.exe",Checksums="SHA256SUMS.txt";
    internal string FileAt(string name)=>Path.Combine(Folder,name);
    internal static InvalidDataException Invalid()=>new(L.S("Файлы лаунчера изменены или неполны. Для обновления выбери «Установить рядом»."));
    internal static VerifiedBundle Inspect(string folder,ReleaseNumber? expected,string? manifest,CancellationToken token)
    {
        folder=Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        PathRules.CheckNoLinks(folder);
        string list=Path.Combine(folder,Checksums);
        PathRules.CheckNoLinks(list);
        using var input=SingleFile.OpenStable(list);
        if(input.Length is <=0 or >4096)throw Invalid();
        string digest=Convert.ToHexString(Hashing.Hash(input,HashAlgorithmName.SHA256,token));
        if(manifest!=null&&manifest!=digest)throw Invalid();
        var required=UpdatePackage.Names.Where(n=>n!=Checksums).ToHashSet(StringComparer.Ordinal);
        input.Position=0;
        using var text=new StreamReader(input,Encoding.UTF8);
        long total=0;
        while(text.ReadLine() is string line){
            token.ThrowIfCancellationRequested();
            if(line.Length<67||line[64..66]!="  "||!required.Remove(line[66..]))throw Invalid();
            var path=Path.Combine(folder,line[66..]);
            PathRules.CheckNoLinks(path);
            using var f=SingleFile.OpenStable(path);
            if(f.Length is <=0 or >268435456||(total+=f.Length)>536870912)throw Invalid();
            if(!Convert.ToHexString(Hashing.Hash(f,HashAlgorithmName.SHA256,token)).Equals(line[..64],StringComparison.OrdinalIgnoreCase))throw Invalid();
        }
        if(required.Count>0)throw Invalid();
        string binary=Path.Combine(folder,App);
        string? label=FileVersionInfo.GetVersionInfo(binary).ProductVersion?.Split('+')[0];
        var version=ReleaseNumber.Parse("v"+label);
        if(version==null||expected!=null&&version!=expected)throw Invalid();
        return new(folder,version,digest);
    }
    internal void Check(CancellationToken token)=>Inspect(Folder,Number,Manifest,token);
    internal async Task SelfCheck(Job job)
    {
        job.Report(new(L.S("Проверка обновления"),Number.Tag),true);
        Check(job.Token);
        // Keep the checked image locked from verification through process creation.
        using var locked=SingleFile.OpenStable(FileAt(App));
        Check(job.Token);
        var start=new ProcessStartInfo(FileAt(App)){UseShellExecute=false,WorkingDirectory=Folder,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden};
        start.ArgumentList.Add("--self-check");
        using var child=Process.Start(start)??throw Invalid();
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(job.Token);
        stop.CancelAfter(TimeSpan.FromMinutes(3));
        try{await child.WaitForExitAsync(stop.Token);}
        catch(OperationCanceledException){
            if(!child.HasExited){child.Kill();await child.WaitForExitAsync();}
            job.Token.ThrowIfCancellationRequested();
            throw new IOException(L.S("Самопроверка новой версии не завершилась. Текущая версия сохранена."));
        }
        if(child.ExitCode!=0)throw new IOException(L.S("Самопроверка новой версии не завершилась. Текущая версия сохранена."));
    }
    // Clean up only a complete, unchanged, known bundle. Never remove extras.
    internal void Clean()
    {
        try{
            Check(default);
            foreach(string name in UpdatePackage.Names){PathRules.CheckNoLinks(FileAt(name));File.Delete(FileAt(name));}
            Directory.Delete(Folder,false);
        }catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or Win32Exception){}
    }
}
internal sealed record PriorInstall(Guid Id,string Tag,string Manifest,string Active)
{
    internal string DirectoryAt(string home)=>Path.Combine(home,".arklite-previous-"+Id.ToString("N"));
    internal VerifiedBundle? Bundle(string home){
        if(Id==Guid.Empty||Tag==null||ReleaseNumber.Parse(Tag) is not {} version||
            Manifest is not {Length:64}||Active is not {Length:64}||
            !Manifest.All(char.IsAsciiHexDigitUpper)||!Active.All(char.IsAsciiHexDigitUpper))return null;
        return new(DirectoryAt(home),version,Manifest);
    }
}

internal static partial class AppSwitch
{
    internal static string Home=>Path.TrimEndingDirectorySeparator(Path.GetFullPath(AppContext.BaseDirectory));
    internal static string Receipt(string home)
    {
        string key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.TrimEndingDirectorySeparator(Path.GetFullPath(home)).ToUpperInvariant())));
        return Path.Combine(LocalStore.Folder,"previous-"+key+".json");
    }
    internal static PriorInstall? ReadPrior(string home,string receipt)
    {
        try{
            PathRules.CheckNoLinks(receipt);
            if(!File.Exists(receipt))return null;
            var value=LocalStore.Read<PriorInstall>(receipt,4096);
            if(value.Bundle(home) is {} bundle&&File.Exists(bundle.FileAt(VerifiedBundle.App)))return value;
        }catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or Win32Exception){}
        return null;
    }
    internal static VerifiedBundle? Previous()
    {
        var prior=ReadPrior(Home,Receipt(Home))?.Bundle(Home);
        return prior?.Number.CompareTo(ReleaseNumber.Current)<0?prior:null;
    }
    internal static void RequireLocation(string dir,params string?[] excluded)
    {
        string root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir));
        PathRules.RequireNtfs(root);
        if(Path.GetPathRoot(root)==root)throw VerifiedBundle.Invalid();
        foreach(var path in excluded){
            if(path==null)continue;
            string forbidden=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            if(root.Equals(forbidden,StringComparison.OrdinalIgnoreCase)||
                root.StartsWith(forbidden+@"\",StringComparison.OrdinalIgnoreCase))
                throw new IOException(L.S("Выбери папку вне игры и сервера."));
        }
    }
    internal static async Task Switch(LiteRelease? release,Job job)
    {
        string home=Home,receipt=Receipt(home);
        if(!string.Equals(Environment.ProcessPath,Path.Combine(home,VerifiedBundle.App),StringComparison.OrdinalIgnoreCase))throw VerifiedBundle.Invalid();
        var current=VerifiedBundle.Inspect(home,ReleaseNumber.Current,null,job.Token);
        var transaction=Guid.NewGuid();
        VerifiedBundle target;
        string? stage=null;
        if(release==null){
            var prior=ReadPrior(home,receipt);
            if(prior?.Active!=current.Manifest||prior.Bundle(home) is not {} old||old.Number.CompareTo(current.Number)>=0)
                throw VerifiedBundle.Invalid();
            target=old;
        }else{
            stage=StageAt(home,transaction);
            Directory.CreateDirectory(stage);
            try{target=await UpdatePackage.Stage(release,stage,job);}
            catch{RemoveEmpty(stage);throw;}
        }
        bool switched=false;
        try{
            await target.SelfCheck(job);
            job.Token.ThrowIfCancellationRequested();
            job.Report(new(L.S("Устанавливаю версию"),target.Number.Tag),true);
            await Handoff(current,target,transaction,job.Token);
            switched=true;
        }finally{
            if(!switched&&stage!=null){target.Clean();RemoveEmpty(stage);}
        }
    }
    static void RemoveEmpty(string folder){
        try{PathRules.CheckNoLinks(folder);Directory.Delete(folder,false);}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
    }
    // The commit runs only after the old process exits. The running recovery copy
    // must remain intact. NTFS keeps the displaced files separately until success.
    internal static void Replace(VerifiedBundle current,VerifiedBundle target,string receipt,CancellationToken token,PriorInstall? recovery=null)
    {
        string home=current.Folder;
        if(!Path.GetFullPath(target.Folder).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(home))+@"\",StringComparison.OrdinalIgnoreCase)||
            current.Number==target.Number||target.Manifest==current.Manifest)throw VerifiedBundle.Invalid();
        var previous=ReadPrior(home,receipt);
        if(target.Number.CompareTo(current.Number)<0&&(previous?.Active!=current.Manifest||previous.Bundle(home)!=target))
            throw VerifiedBundle.Invalid();
        current.Check(token);target.Check(token);
        PathRules.CheckNoLinks(receipt);
        var saved=new PriorInstall(Guid.NewGuid(),current.Number.Tag,current.Manifest,target.Manifest);
        if(recovery!=null){
            if(recovery.Bundle(home) is not {} check||check.Manifest!=current.Manifest||check.Number!=current.Number||
                recovery.Active!=target.Manifest||check.Folder==target.Folder)throw VerifiedBundle.Invalid();
            check.Check(token);
        }
        var backup=saved.Bundle(home)!;
        Directory.CreateDirectory(backup.Folder);
        PathRules.CheckNoLinks(backup.Folder);
        var moved=new Stack<string>();
        try{
            token.ThrowIfCancellationRequested();
            // Once the short commit begins, finish it or recover in reverse order.
            foreach(string name in UpdatePackage.Names.OrderBy(n=>n==VerifiedBundle.App)){
                PathRules.CheckNoLinks(backup.FileAt(name));PathRules.CheckNoLinks(current.FileAt(name));PathRules.CheckNoLinks(target.FileAt(name));
                File.Replace(target.FileAt(name),current.FileAt(name),backup.FileAt(name));
                moved.Push(name);
            }
            (target with{Folder=home}).Check(default);
            backup.Check(default);
            recovery?.Bundle(home)!.Check(default);
            LocalStore.Save(receipt,recovery??saved);
        }catch{
            try{
                while(moved.TryPop(out var name)){
                    File.Replace(backup.FileAt(name),current.FileAt(name),target.FileAt(name));
                }
                current.Check(default);
                RemoveEmpty(backup.Folder);
            }catch(Exception e)when(e is IOException or InvalidDataException or Win32Exception or UnauthorizedAccessException){
                throw new IOException(L.S("Не удалось вернуть часть файлов. Сохрани папку предыдущей версии и установи лаунчер рядом.")+"\n"+backup.Folder,e);
            }
            throw;
        }
        if(recovery!=null)backup.Clean();
        if(previous?.Active==current.Manifest&&previous.Bundle(home) is {} older&&older.Folder!=target.Folder&&previous.Id!=recovery?.Id)older.Clean();
    }
}
