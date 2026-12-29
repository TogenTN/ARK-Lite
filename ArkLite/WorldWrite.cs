using System.Diagnostics;
using System.Text.RegularExpressions;
namespace ArkLite;

// RCON can acknowledge SaveWorld before ARK finishes replacing the world file.
// A response by itself, an old timestamp, a backup or a different map never
// authorizes DoExit. Never poll by reading the entire world into memory.
internal static class WorldWrite
{
    internal static string Ascended(AsaServer host,uint map)
    {
        var name=AsaMap.Get(map).Code;
        return Path.Combine(GameSettings.Saved(host.Root),"SavedArks",name,name+".ark");
    }
    internal static string Evolved(string root,ServerPlan plan)
    {
        var checkedPlan=plan.Checked();
        return Path.Combine(GameSettings.Saved(root),checkedPlan.Save,checkedPlan.Info.World.Code+".ark");
    }
    // During polling, do not take a read lock on the existing save. The
    // server may be about to truncate or atomically replace it at any moment.
    [DllImport("kernel32.dll",ExactSpelling=true,CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string name,uint access,FileShare share,IntPtr security,
        FileMode mode,uint flags,IntPtr template);
    static FileIdentity? Sample(string path)
    {
        PathRules.CheckNoLinks(path);
        const uint openReparsePoint=0x00200000;
        using var handle=CreateFileW(Storage.Long(path),0,FileShare.ReadWrite|FileShare.Delete,
            IntPtr.Zero,FileMode.Open,openReparsePoint,IntPtr.Zero);
        if(!handle.IsInvalid)return Storage.EnsureLocation(handle,path);
        int error=Marshal.GetLastWin32Error();
        if(error is 2 or 3 or 32 or 33)return null;
        throw new IOException(L.S("Проверь путь к сохранению мира."),new Win32Exception(error));
    }
    static FileIdentity? Observe(string path)
    {
        PathRules.CheckNoLinks(path);
        try{
            using var handle=SingleFile.OpenStable(path,out var id,repeated:true);
            if(id.Links!=1)throw new InvalidDataException(L.S("Проверь путь к сохранению мира."));
            return id;
        }catch(FileNotFoundException){return null;}
        catch(DirectoryNotFoundException){return null;}
    }
    static bool Ready(FileIdentity? prior,FileIdentity current,long since)
        =>current.Links==1&&current.Size>=4096&&current.Modified>=since&&current.Modified<=DateTime.UtcNow.AddSeconds(3).ToFileTimeUtc()
            &&(prior is not {} before||current.Modified>before.Modified);
    internal static async Task SaveThenExit(string path,Func<CancellationToken,Task<string>> save,
        Func<CancellationToken,Task> exit,Action waiting,CancellationToken ct,
        int timeoutMs=90000,int quietMs=1200)
    {
        ct.ThrowIfCancellationRequested();
        if(!Path.IsPathFullyQualified(path)||!path.EndsWith(".ark",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(L.S("Проверь путь к сохранению мира."));
        var before=Observe(path);
        // NTFS timestamps can lag GetSystemTimePreciseAsFileTime by a clock tick.
        // Still require a strictly newer write than the snapshot taken above.
        long since=DateTime.UtcNow.AddMilliseconds(-32).ToFileTimeUtc();
        var message=await save(ct);
        ct.ThrowIfCancellationRequested();
        if(Regex.IsMatch(message,@"\b(error|failed|denied|invalid|unknown command|not authorized|not allowed|cannot save|could not save|couldn't save|unable to save|not saved)\b",
                RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))
            throw new IOException(L.S("Сервер отклонил сохранение. Команда остановки не отправлена."));
        waiting();
        var clock=Stopwatch.StartNew();
        FileIdentity? candidate=null;long stable=0;
        while(clock.ElapsedMilliseconds<timeoutMs){
            ct.ThrowIfCancellationRequested();
            var current=Sample(path);
            if(current is {} id&&Ready(before,id,since)){
                if(candidate!=id){candidate=id;stable=clock.ElapsedMilliseconds;}
                else if(clock.ElapsedMilliseconds-stable>=quietMs){
                    // Only a quiet candidate is opened without write sharing.
                    // A still-open writer or a last-second replacement resets the wait.
                    FileIdentity? closed;
                    try{closed=Observe(path);}
                    catch(IOException e)when((e.HResult&65535) is 32 or 33){closed=null;}
                    if(closed==id){
                        ct.ThrowIfCancellationRequested();
                        await exit(ct);
                        return;
                    }
                    candidate=null;
                }
            }else candidate=null;
            await Task.Delay(Math.Clamp(quietMs/4,25,250),ct);
        }
        throw new IOException(L.S("Не удалось подтвердить запись мира. Команда остановки не отправлена. Проверь место на диске и повтори попытку."));
    }
}
