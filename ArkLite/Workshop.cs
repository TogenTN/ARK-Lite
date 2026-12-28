using SteamKit2;
using SteamKit2.Internal;
namespace ArkLite;

internal record ModState(ulong Id,string Title,bool Ready,long GameBytes,long CacheBytes,uint Stamp,bool Listed)
{
    internal long Total=>GameBytes+CacheBytes;
}
internal record PublicMod(ulong Id,string Title,uint App,uint Updated,long Size,ulong[] Children,bool Collection,bool Found)
{
    internal bool Acceptable=>Found&&App==Catalog.App&&!Collection&&!Unsupported;
    internal bool Unsupported {get;init;}
    internal bool Truncated {get;init;}
    internal uint Followers {get;init;}
    internal static PublicMod From(PublishedFileDetails d)
    {
        var children=d.children.OrderBy(c=>c.sortorder).Select(c=>c.publishedfileid)
            .Where(id=>id is >0 and <=9999999999999999999UL && id!=d.publishedfileid).Distinct().Take(201).ToArray();
        return new(d.publishedfileid,Verified.Visible(d.title,100).Trim(),d.consumer_appid,d.time_updated,
            (long)Math.Min((ulong)long.MaxValue,d.file_size),children.Take(200).ToArray(),d.file_type==2,d.result==1){
            Unsupported=d.file_type is not (0 or 2 or 15)||d.banned||d.incompatible,
            Truncated=children.Length>200||d.num_children>d.children.Count,Followers=d.subscriptions
        };
    }
}
internal record ModCheck(ulong[] Absent,ulong[] Wrong,ulong[] Outdated,ulong[] Needs,ulong[] Unavailable)
{
    internal bool Blocked=>Absent.Length+Wrong.Length+Needs.Length>0;
    internal static ModCheck Compare(IEnumerable<ulong> ids,ModState[] disk,IReadOnlyDictionary<ulong,PublicMod> news)
    {
        var desired=ids.Distinct().ToArray();var local=disk.ToDictionary(x=>x.Id);
        var present=desired.Where(i=>local.TryGetValue(i,out var s)&&s.Ready).ToArray();
        var known=desired.Where(news.ContainsKey).Select(i=>news[i]).Where(d=>d.Found).ToArray();
        return new(desired.Except(present).ToArray(),known.Where(d=>!d.Acceptable).Select(d=>d.Id).ToArray(),
            known.Where(d=>local.TryGetValue(d.Id,out var item)&&item.Stamp!=0&&d.Updated>item.Stamp).Select(d=>d.Id).ToArray(),
            known.Where(d=>d.Acceptable).SelectMany(d=>d.Children).Distinct().Except(desired).ToArray(),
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
        if(path==null)return "Workshop "+id;
        foreach(string candidate in new[]{path,Path.Combine(path,"WindowsNoEditor"),Path.Combine(path,"Windows")})
            if(ReadTitle(candidate) is {} label)return label;
        return "Workshop "+id;
    }
    static string? ReadTitle(string path){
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
        return null;
    }
    static bool Real(string path,bool folder=false){
        try{
            var attr=File.GetAttributes(path);
            return (attr&(FileAttributes.ReparsePoint|FileAttributes.Offline))==0&&
                attr.HasFlag(FileAttributes.Directory)==folder&&(folder||new FileInfo(path).Length>0);
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException){return false;}
    }
    static bool Number(string? raw,out ulong value)=>ulong.TryParse(raw,NumberStyles.None,CultureInfo.InvariantCulture,out value)&&
        ModInput.Valid(value)&&raw==value.ToString(CultureInfo.InvariantCulture);
    static long Size(string path,Job job)
    {
        if(!Real(path,true))return 0;
        PathRules.CheckNoLinks(path);
        long total=0;int n=0;
        var opts=new EnumerationOptions{IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.Offline,RecurseSubdirectories=true,MaxRecursionDepth=64};
        foreach(var f in new DirectoryInfo(path).EnumerateFiles("*",opts)){
            job.Token.ThrowIfCancellationRequested();if((++n%128)==0)job.WaitAsync().GetAwaiter().GetResult();total+=f.Length;
        }
        return total;
    }
    internal static bool TransferInProgress(IEnumerable<Library> libs,IEnumerable<ulong> desired)
    {
        var ids=desired.ToHashSet();
        foreach(var lib in libs.DistinctBy(l=>l.Root,StringComparer.OrdinalIgnoreCase)){
            var workshop=Path.Combine(lib.Apps,"workshop");
            foreach(var part in new[]{"downloads","temp"}){
                string path=Path.Combine(workshop,part,"346110");
                if(!Directory.Exists(path))continue;
                PathRules.CheckNoLinks(path);
                if(Directory.EnumerateFileSystemEntries(path).Any())return true;
            }
            var acf=Path.Combine(workshop,"appworkshop_346110.acf");
            if(!File.Exists(acf))continue;
            PathRules.CheckNoLinks(acf);
            var data=SteamFiles.ReadKv(acf);
            var installed=data["WorkshopItemsInstalled"];
            foreach(var item in data["WorkshopItemDetails"].Children){
                if(!Number(item.Name,out var id)||!ids.Contains(id))continue;
                var old=installed[item.Name!]["manifest"].AsUnsignedLong();
                var next=item["manifest"].AsUnsignedLong();
                if(old!=0&&next!=0&&old!=next)return true;
            }
        }
        return false;
    }
    internal static ulong[] Ready(string game)
    {
        string folder=InstalledFolder(game);if(!Directory.Exists(folder))return [];
        PathRules.CheckNoLinks(folder);
        return Directory.EnumerateFiles(folder,"*.mod").Where(x=>Number(Path.GetFileNameWithoutExtension(x),out var id)&&
            Real(x)&&Real(Path.Combine(folder,id.ToString(CultureInfo.InvariantCulture)),true))
            .Select(x=>ulong.Parse(Path.GetFileNameWithoutExtension(x),CultureInfo.InvariantCulture)).ToArray();
    }
    internal static ModState[] Scan(IEnumerable<Library> libs,string? game,Job job)
    {
        var times=new Dictionary<ulong,uint>();
        var caches=new Dictionary<ulong,List<string>>();
        var ids=new HashSet<ulong>();
        foreach(var lib in libs.DistinctBy(l=>l.Root,StringComparer.OrdinalIgnoreCase)){
            string acf=Path.Combine(lib.Apps,@"workshop\appworkshop_346110.acf");
            if(File.Exists(acf)){
                PathRules.CheckNoLinks(acf);
                var data=SteamFiles.ReadKv(acf);
                foreach(var item in data["WorkshopItemsInstalled"].Children){
                    if(!Number(item.Name,out var id))continue;
                    times[id]=Math.Max(times.GetValueOrDefault(id),item["timeupdated"].AsUnsignedInteger());ids.Add(id);
                }
            }
            if(!Directory.Exists(Cache(lib)))continue;
            PathRules.CheckNoLinks(Cache(lib));
            foreach(var folder in new DirectoryInfo(Cache(lib)).EnumerateDirectories()){
                if(!Number(folder.Name,out var id)||!Real(folder.FullName,true))continue;
                ids.Add(id);if(!caches.TryGetValue(id,out var list))caches[id]=list=[];
                list.Add(folder.FullName);
            }
        }
        string? unpacked=game==null?null:InstalledFolder(game);var ready=new HashSet<ulong>();
        if(game!=null&&Directory.Exists(unpacked)){
            PathRules.CheckNoLinks(unpacked);
            ready.UnionWith(Ready(game));ids.UnionWith(ready);
            foreach(var dir in new DirectoryInfo(unpacked).EnumerateDirectories())if(Number(dir.Name,out var id)&&Real(dir.FullName,true))ids.Add(id);
            foreach(var file in Directory.EnumerateFiles(unpacked,"*.mod"))if(Number(Path.GetFileNameWithoutExtension(file),out var num)&&Real(file))ids.Add(num);
        }
        var result=new List<ModState>();
        foreach(ulong id in ids){
            job.WaitAsync().GetAwaiter().GetResult();
            string? mod=unpacked==null?null:Path.Combine(unpacked,id.ToString());
            var list=caches.GetValueOrDefault(id)??[];
            if(job.Due)job.Report(new(L.S("Проверяю Мастерскую"),L.S("Мод ")+id,result.Count,ids.Count,Unit:ProgressUnit.Files));
            long gameBytes=mod==null?0:Size(mod,job);
            if(mod!=null&&Real(mod+".mod"))gameBytes+=new FileInfo(mod+".mod").Length;
            string title=GetTitle(gameBytes>0?mod:null,id);
            if(title=="Workshop "+id)title=GetTitle(list.FirstOrDefault(),id);
            result.Add(new(id,title,ready.Contains(id),gameBytes,list.Sum(p=>Size(p,job)),times.GetValueOrDefault(id),times.ContainsKey(id)));
        }
        return result.OrderByDescending(i=>i.Total).ToArray();
    }
}
internal sealed partial class SteamSession
{
    internal static async Task<PublicMod[]> SearchWorkshop(string words,int page,CancellationToken token)
    {
        var query=Verified.Visible(words,100).Trim();
        if(page is <1 or >100)throw new ArgumentOutOfRangeException(nameof(page));
        await using var session=new SteamSession(true);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(32));var ct=timeout.Token;
        await session.ConnectTransportAsync(ct);
        session.user.LogOnAnonymous();
        if((await session.logged.Task.WaitAsync(TimeSpan.FromSeconds(15),ct)).Result!=EResult.OK)throw Expired();
        var service=session.client.GetHandler<SteamUnifiedMessages>()!.CreateService<PublishedFile>();
        var req=new CPublishedFile_QueryFiles_Request{
            appid=Catalog.App,numperpage=12,page=(uint)page,filetype=0,return_details=true,return_children=true,
            query_type=(uint)(query==""?SteamKit2.EPublishedFileQueryType.RankedByTotalUniqueSubscriptions:SteamKit2.EPublishedFileQueryType.RankedByTextSearch)
        };
        if(query!="")req.search_text=query;
        var reply=await service.QueryFiles(req).ToTask().WaitAsync(TimeSpan.FromSeconds(15),ct);
        if(reply.Result!=EResult.OK)throw new IOException(L.S("Steam не вернул описания модов. Можно открыть их страницы вручную."));
        return reply.Body.publishedfiledetails.Select(PublicMod.From)
            .Where(i=>i.Acceptable&&i.Id is >0 and <=9999999999999999999UL&&i.Title.Length!=0)
            .DistinctBy(i=>i.Id).Take(12).ToArray();
    }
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
                result[info.publishedfileid]=PublicMod.From(info);
            }
        }
        return result;
    }
}
