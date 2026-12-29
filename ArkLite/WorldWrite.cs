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
            FileIdentity? current;
            try{current=Observe(path);}
            catch(IOException e)when((e.HResult&65535) is 32 or 33){current=null;}
            if(current is {} id&&Ready(before,id,since)){
                if(candidate!=id){candidate=id;stable=clock.ElapsedMilliseconds;}
                else if(clock.ElapsedMilliseconds-stable>=quietMs){
                    ct.ThrowIfCancellationRequested();
                    await exit(ct);
                    return;
                }
            }else candidate=null;
            await Task.Delay(Math.Clamp(quietMs/4,25,250),ct);
        }
        throw new IOException(L.S("Не удалось подтвердить запись мира. Команда остановки не отправлена. Проверь место на диске и повтори попытку."));
    }
}
