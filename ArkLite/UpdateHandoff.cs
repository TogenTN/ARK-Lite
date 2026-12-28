using System.IO.Pipes;
using System.Windows;
namespace ArkLite;

// The verified copy retained for rollback does the swap. An executing single-file
// .NET application can reopen its own image, so it must exit before replacement.
internal static partial class AppSwitch
{
    const string Prefix=".arklite-previous-";
    sealed record SwitchRequest(string Tag,string Manifest,string Language);
    static string StageAt(string home,Guid id)=>Path.Combine(home,".arklite-update-"+id.ToString("N"));
    static string Channel(Guid id)=>"ArkLite-v1-"+id.ToString("N");
    [DllImport("kernel32.dll",ExactSpelling=true,SetLastError=true)]
    static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out uint id);
    [DllImport("kernel32.dll",ExactSpelling=true,SetLastError=true)]
    static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe,out uint id);
    internal static bool RecoverySlot(string folder,out Guid id)
    {
        string name=Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
        id=Guid.Empty;
        return name.StartsWith(Prefix,StringComparison.Ordinal)&&Guid.TryParseExact(name[Prefix.Length..],"N",out id)&&id!=Guid.Empty;
    }
    static async Task Send(Stream channel,byte[] bytes,CancellationToken token)
    {
        if(bytes.Length is <1 or >1024)throw VerifiedBundle.Invalid();
        await channel.WriteAsync(BitConverter.GetBytes(bytes.Length),token);
        await channel.WriteAsync(bytes,token);
        await channel.FlushAsync(token);
    }
    static async Task<byte[]> Receive(Stream channel,CancellationToken token)
    {
        byte[] header=new byte[4];await channel.ReadExactlyAsync(header,token);
        int length=BitConverter.ToInt32(header);
        if(length is <1 or >1024)throw VerifiedBundle.Invalid();
        var body=new byte[length];await channel.ReadExactlyAsync(body,token);return body;
    }
    internal static PriorInstall CopyCurrent(VerifiedBundle current,VerifiedBundle target,Guid id,CancellationToken token)
    {
        var saved=new PriorInstall(id,current.Number.Tag,current.Manifest,target.Manifest);
        var backup=saved.Bundle(current.Folder)??throw VerifiedBundle.Invalid();
        if(Directory.Exists(backup.Folder)||File.Exists(backup.Folder))throw VerifiedBundle.Invalid();
        Storage.RequireSpace(current.Folder,UpdatePackage.Names.Sum(n=>new FileInfo(current.FileAt(n)).Length),64L<<20);
        var created=new List<string>();
        try{
            Directory.CreateDirectory(backup.Folder);PathRules.CheckNoLinks(backup.Folder);
            foreach(string name in UpdatePackage.Names){
                token.ThrowIfCancellationRequested();
                PathRules.CheckNoLinks(current.FileAt(name));
                using var input=SingleFile.OpenStable(current.FileAt(name));
                string path=backup.FileAt(name);
                using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                Storage.EnsureLocation(output.SafeFileHandle,path);
                created.Add(path);input.CopyTo(output);output.Flush(true);
            }
            backup.Check(token);
            return saved;
        }catch{
            foreach(var path in created){
                try{PathRules.CheckNoLinks(path);File.Delete(path);}
                catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
            }
            RemoveEmpty(backup.Folder);throw;
        }
    }
    static async Task Handoff(VerifiedBundle current,VerifiedBundle target,Guid id,CancellationToken token)
    {
        var recovery=CopyCurrent(current,target,id,token);
        var backup=recovery.Bundle(current.Folder)!;
        Process? child=null;
        bool committed=false;
        try{
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(60));
            using var server=new NamedPipeServerStream(Channel(id),PipeDirection.InOut,1,PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
            using var image=SingleFile.OpenStable(backup.FileAt(VerifiedBundle.App));
            backup.Check(token);
            var start=new ProcessStartInfo(backup.FileAt(VerifiedBundle.App)){
                UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
                WorkingDirectory=backup.Folder,ArgumentList={"--finish-update"}};
            child=Process.Start(start)??throw VerifiedBundle.Invalid();
            var connect=server.WaitForConnectionAsync(deadline.Token);
            if(await Task.WhenAny(connect,child.WaitForExitAsync(deadline.Token))!=connect)throw VerifiedBundle.Invalid();
            await connect;
            if(!GetNamedPipeClientProcessId(server.SafePipeHandle,out uint client)||client!=child.Id)throw VerifiedBundle.Invalid();
            var info=new SwitchRequest(target.Number.Tag,target.Manifest,L.Code);
            await Send(server,JsonSerializer.SerializeToUtf8Bytes(info,LocalStore.Json),deadline.Token);
            if(!(await Receive(server,deadline.Token)).SequenceEqual("ready"u8.ToArray()))throw VerifiedBundle.Invalid();
            token.ThrowIfCancellationRequested();
            await Send(server,"commit"u8.ToArray(),deadline.Token);
            committed=true;
        }catch(OperationCanceledException)when(!token.IsCancellationRequested){
            throw new IOException(L.S("Самопроверка новой версии не завершилась. Текущая версия сохранена."));
        }finally{
            if(!committed){
                if(child!=null&&!child.HasExited)child.WaitForExit(3000);
                backup.Clean();
            }
            child?.Dispose();
        }
    }
    static void StartBundle(VerifiedBundle package)
    {
        using var image=SingleFile.OpenStable(package.FileAt(VerifiedBundle.App));
        package.Check(default);
        Process.Start(new ProcessStartInfo(package.FileAt(VerifiedBundle.App)){
            UseShellExecute=false,WorkingDirectory=package.Folder})?.Dispose();
    }
    // Both peers verify the OS process on the private pipe. No install path,
    // command, URL or argument list can be supplied through the channel.
    internal static int Worker()
    {
        VerifiedBundle? live=null;
        bool accepted=false;
        try{
            string folder=Home;
            if(!RecoverySlot(folder,out var id))return 41;
            string home=Directory.GetParent(folder)!.FullName;
            RequireLocation(home);
            string receipt=Receipt(home);
            using var pipe=new NamedPipeClientStream(".",Channel(id),PipeDirection.InOut,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
            pipe.Connect(10000);
            if(!GetNamedPipeServerProcessId(pipe.SafePipeHandle,out var pid))return 42;
            using var parent=Process.GetProcessById(checked((int)pid));
            if(!string.Equals(parent.MainModule?.FileName,Path.Combine(home,VerifiedBundle.App),StringComparison.OrdinalIgnoreCase))return 42;
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var request=JsonSerializer.Deserialize<SwitchRequest>(Receive(pipe,timeout.Token).GetAwaiter().GetResult(),LocalStore.Json);
            if(request==null||request.Manifest is not {Length:64}||!request.Manifest.All(char.IsAsciiHexDigitUpper)||
                ReleaseNumber.Parse(request.Tag) is not {} version||version==ReleaseNumber.Current)return 43;
            L.Select(request.Language);
            live=VerifiedBundle.Inspect(home,ReleaseNumber.Current,null,timeout.Token);
            var saved=new PriorInstall(id,live.Number.Tag,live.Manifest,request.Manifest);
            var recovery=saved.Bundle(home)!;
            if(recovery.Folder!=folder||Environment.ProcessPath!=recovery.FileAt(VerifiedBundle.App))return 44;
            recovery.Check(timeout.Token);
            string stage=StageAt(home,id);
            VerifiedBundle target;
            if(version.CompareTo(live.Number)>0)target=new(Path.Combine(stage,"ARK Lite "+version.Label),version,request.Manifest);
            else{
                var prior=ReadPrior(home,receipt);
                if(prior?.Active!=live.Manifest||prior.Bundle(home) is not {} old||
                    old.Number!=version||old.Manifest!=request.Manifest)return 45;
                target=old;
            }
            target.Check(timeout.Token);
            Send(pipe,"ready"u8.ToArray(),timeout.Token).GetAwaiter().GetResult();
            if(!Receive(pipe,timeout.Token).GetAwaiter().GetResult().SequenceEqual("commit"u8.ToArray()))return 46;
            if(!parent.WaitForExit(60000))return 47;
            using(var guard=new Mutex(true,Program.Instance,out bool fresh)){
                if(!fresh)return 48;
                accepted=true;
                Replace(live,target,receipt,default,saved);
                live=target with{Folder=home};
                RemoveEmpty(target.Folder);
                if(version.CompareTo(ReleaseNumber.Current)>0)RemoveEmpty(stage);
            }
            StartBundle(live);
            return 0;
        }catch(Exception error){
            if(accepted&&live!=null){
                MessageBox.Show(Program.SafeError(error),"ARK Lite",MessageBoxButton.OK,MessageBoxImage.Warning);
                try{StartBundle(live);}catch(Exception){}
            }
            return 49;
        }
    }
}
