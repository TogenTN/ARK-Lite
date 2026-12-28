using SteamKit2;
using SteamKit2.Internal;
namespace ArkLite;

internal record ModState(ulong Id,string Title,bool Ready,long GameBytes,long CacheBytes,uint Stamp,bool Listed)
{
    internal long Total=>GameBytes+CacheBytes;
}
internal record PublicMod(ulong Id,string Title,uint App,uint Updated,long Size,ulong[] Children,bool Collection,bool Found);
internal record ModCheck(ulong[] Absent,ulong[] Wrong,ulong[] Outdated,ulong[] Needs,ulong[] Unavailable)
{
    internal bool Blocked=>Absent.Length+Wrong.Length+Needs.Length>0;
    internal static ModCheck Compare(IEnumerable<ulong> ids,ModState[] disk,IReadOnlyDictionary<ulong,PublicMod> news)
    {
        var desired=ids.Distinct().ToArray();var local=disk.ToDictionary(x=>x.Id);
        var present=desired.Where(i=>local.TryGetValue(i,out var s)&&s.Ready).ToArray();
        var known=desired.Where(news.ContainsKey).Select(i=>news[i]).Where(d=>d.Found).ToArray();
        return new(desired.Except(present).ToArray(),known.Where(d=>d.App!=Catalog.App||d.Collection).Select(d=>d.Id).ToArray(),
            known.Where(d=>local.TryGetValue(d.Id,out var item)&&item.Stamp!=0&&d.Updated>item.Stamp).Select(d=>d.Id).ToArray(),
            known.Where(d=>!d.Collection&&d.App==Catalog.App).SelectMany(d=>d.Children).Distinct().Except(desired).ToArray(),
            desired.Where(i=>!news.TryGetValue(i,out var d)||!d.Found).ToArray());
    }
}
internal static class Workshop
{
    internal static string Uri(ulong id)=>"steam://url/CommunityFilePage/"+id;
    internal static string Web(ulong id)=>"https://steamcommunity.com/sharedfiles/filedetails/?id="+id;
    internal static string InstalledFolder(string game)=>Path.Combine(game,@"ShooterGame\Content\Mods");
    static string Cache(Library lib)=>Path.Combine(lib.Apps,@"workshop\content\346110");
    static string GetTitle(string? path,ulong id){
        if(path!=null)try{
            var info=Path.Combine(path,"mod.info");
            PathRules.CheckNoLinks(info);
            using var r=new BinaryReader(File.OpenRead(info));
            int len=r.ReadInt32();
            if(len is >0 and <=512 or <-1 and >=-256){
                string text=len>0?Encoding.UTF8.GetString(r.ReadBytes(len)):Encoding.Unicode.GetString(r.ReadBytes(-2*len));
                string clean=Verified.Visible(text.TrimEnd('\0'),90);
                if(clean.Length>=2&&!clean.Contains('\uFFFD'))return clean;
            }
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
        return "Workshop "+id;
    }
    static long Size(string path,Job job)
    {
        if(!Directory.Exists(path))return 0;
        PathRules.CheckNoLinks(path);
        long total=0;
        var opts=new EnumerationOptions{IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.Offline,RecurseSubdirectories=true,MaxRecursionDepth=64};
        foreach(var f in new DirectoryInfo(path).EnumerateFiles("*",opts)){
            job.Token.ThrowIfCancellationRequested();total+=f.Length;
        }
        return total;
    }
    internal static ulong[] Ready(string game)
    {
        string folder=InstalledFolder(game);if(!Directory.Exists(folder))return [];
        PathRules.CheckNoLinks(folder);
        return Directory.EnumerateFiles(folder,"*.mod").Where(x=>ulong.TryParse(Path.GetFileNameWithoutExtension(x),out var id)&&id!=0&&File.Exists(x)&&
            new FileInfo(x).Length>0&&Directory.Exists(Path.Combine(folder,id.ToString())))
            .Select(x=>ulong.Parse(Path.GetFileNameWithoutExtension(x))).ToArray();
    }
    internal static ModState[] Scan(IEnumerable<Library> libs,string? game,Job job)
    {
        var times=new Dictionary<ulong,uint>();
        var caches=new Dictionary<ulong,List<string>>();
        var ids=new HashSet<ulong>();
        foreach(var lib in libs){
            string acf=Path.Combine(lib.Apps,@"workshop\appworkshop_346110.acf");
            if(File.Exists(acf)){
                PathRules.CheckNoLinks(acf);
                var data=SteamFiles.ReadKv(acf);
                foreach(var item in data["WorkshopItemsInstalled"].Children){
                    if(!ulong.TryParse(item.Name,out var id)||id==0)continue;
                    times[id]=item["timeupdated"].AsUnsignedInteger();ids.Add(id);
                }
            }
            if(!Directory.Exists(Cache(lib)))continue;
            PathRules.CheckNoLinks(Cache(lib));
            foreach(var folder in new DirectoryInfo(Cache(lib)).EnumerateDirectories()){
                if(!ulong.TryParse(folder.Name,out var id)||id==0||folder.Attributes.HasFlag(FileAttributes.ReparsePoint))continue;
                ids.Add(id);if(!caches.TryGetValue(id,out var list))caches[id]=list=[];
                list.Add(folder.FullName);
            }
        }
        string? unpacked=game==null?null:InstalledFolder(game);var ready=new HashSet<ulong>();
        if(game!=null&&Directory.Exists(unpacked)){
            PathRules.CheckNoLinks(unpacked);
            ready.UnionWith(Ready(game));ids.UnionWith(ready);
            foreach(var dir in new DirectoryInfo(unpacked).EnumerateDirectories())if(ulong.TryParse(dir.Name,out var id)&&id!=0)ids.Add(id);
        }
        var result=new List<ModState>();
        foreach(ulong id in ids){
            job.WaitAsync().GetAwaiter().GetResult();
            string? mod=unpacked==null?null:Path.Combine(unpacked,id.ToString());
            var list=caches.GetValueOrDefault(id)??[];
            if(job.Due)job.Report(new(L.S("Проверяю Мастерскую"),L.S("Мод ")+id,result.Count,ids.Count,Unit:ProgressUnit.Files));
            long gameBytes=mod==null?0:Size(mod,job);
            if(mod!=null&&File.Exists(mod+".mod"))gameBytes+=new FileInfo(mod+".mod").Length;
            string title=GetTitle(gameBytes>0?mod:list.FirstOrDefault(),id);
            result.Add(new(id,title,ready.Contains(id),gameBytes,list.Sum(p=>Size(p,job)),times.GetValueOrDefault(id),times.ContainsKey(id)));
        }
        return result.OrderByDescending(i=>i.Total).ToArray();
    }
}
internal sealed partial class SteamSession
{
    // The optional workshop lookup uses an anonymous Steam connection only.
    internal static async Task<Dictionary<ulong,PublicMod>> DescribeModsAsync(IEnumerable<ulong> ids,CancellationToken token)
    {
        var wanted=ids.Where(id=>id!=0).Distinct().Take(200).ToArray();if(wanted.Length==0)return [];
        await using var session=new SteamSession(true);
        using var time=CancellationTokenSource.CreateLinkedTokenSource(token);
        time.CancelAfter(TimeSpan.FromSeconds(75));var ct=time.Token;
        await session.ConnectTransportAsync(ct);
        session.user.LogOnAnonymous();
        var log=await session.logged.Task.WaitAsync(TimeSpan.FromSeconds(25),ct);
        if(log.Result!=EResult.OK)throw Expired();
        var service=session.client.GetHandler<SteamUnifiedMessages>()!.CreateService<PublishedFile>();
        var result=new Dictionary<ulong,PublicMod>();
        foreach(var chunk in wanted.Chunk(40)){
            var req=new CPublishedFile_GetDetails_Request{includechildren=true};
            req.publishedfileids.AddRange(chunk);
            var reply=await service.GetDetails(req).ToTask().WaitAsync(TimeSpan.FromSeconds(20),ct);
            if(reply.Result!=EResult.OK)throw new IOException(L.S("Steam не вернул описания модов. Можно открыть их страницы вручную."));
            foreach(var info in reply.Body.publishedfiledetails){
                if(!chunk.Contains(info.publishedfileid))continue;
                result[info.publishedfileid]=new(info.publishedfileid,Verified.Visible(info.title,100),info.consumer_appid,info.time_updated,
                    checked((long)info.file_size),info.children.Select(c=>c.publishedfileid).Where(id=>id>0&&id!=info.publishedfileid).Distinct().Take(200).ToArray(),
                    info.file_type==2,info.result==1);
            }
        }
        return result;
    }
}
