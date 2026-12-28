using System.Net.Http;
using System.Text.RegularExpressions;
using System.Reflection;
namespace ArkLite;

internal sealed record ReleaseNumber(int Major,int Minor,int Patch,int Beta):IComparable<ReleaseNumber>
{
    static readonly Regex Tags=new(@"\Av(0|[1-9][0-9]{0,3})\.(0|[1-9][0-9]{0,3})\.(0|[1-9][0-9]{0,3})(?:-beta\.([1-9][0-9]{0,3}))?\z",RegexOptions.CultureInvariant);
    internal string Label=>FormattableString.Invariant($"{Major}.{Minor}.{Patch}")+(Beta==0?"":"-beta."+Beta.ToString(CultureInfo.InvariantCulture));
    internal string Tag=>"v"+Label;
    internal string Badge=>FormattableString.Invariant($"{Major}.{Minor}")+
        (Patch==0?"":"."+Patch.ToString(CultureInfo.InvariantCulture))+
        (Beta==0?"":" β"+Beta.ToString(CultureInfo.InvariantCulture));
    internal string Asset=>"ARK-Lite-"+(Patch==0?FormattableString.Invariant($"{Major}.{Minor}"):FormattableString.Invariant($"{Major}.{Minor}.{Patch}"))+"-Windows-x64.zip";
    internal static ReleaseNumber? Parse(string tag)
    {
        var m=Tags.Match(tag);
        int Group(int i)=>m.Groups[i].Success?int.Parse(m.Groups[i].Value,CultureInfo.InvariantCulture):0;
        return m.Success?new(Group(1),Group(2),Group(3),Group(4)):null;
    }
    internal static readonly ReleaseNumber Current=Parse("v"+typeof(ReleaseNumber).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0])!;
    public int CompareTo(ReleaseNumber? other)=>other==null?1:
        (Major,Minor,Patch,Beta==0?int.MaxValue:Beta).CompareTo((other.Major,other.Minor,other.Patch,other.Beta==0?int.MaxValue:other.Beta));
}

internal sealed record RemoteFile(string Url,long Size,string Hash);
internal sealed record LiteRelease(ReleaseNumber Number,RemoteFile Zip)
{
    internal const string Repository="TogenTN/ARK-Lite";
    internal static string Address(ReleaseNumber version)=>"https://github.com/"+Repository+"/releases/download/"+version.Tag+"/"+version.Asset;
    internal static LiteRelease? Find(string json)
    {
        using var feed=JsonDocument.Parse(json,new(){MaxDepth=18});
        static string Get(JsonElement item,string field)=>item.TryGetProperty(field,out var value)&&value.ValueKind==JsonValueKind.String?value.GetString()??"":"";
        LiteRelease? recent=null;
        foreach(var row in feed.RootElement.EnumerateArray()){
            var version=ReleaseNumber.Parse(Get(row,"tag_name"));
            if(version==null||version.CompareTo(recent?.Number)<=0||!row.TryGetProperty("draft",out var draft)||draft.ValueKind!=JsonValueKind.False||
               !row.TryGetProperty("assets",out var list)||list.ValueKind!=JsonValueKind.Array)continue;
            foreach(var asset in list.EnumerateArray()){
                var url=Get(asset,"browser_download_url");
                var digest=Get(asset,"digest");
                if(Get(asset,"state")!="uploaded"||Get(asset,"name")!=version.Asset||url!=Address(version)||
                    !Regex.IsMatch(digest,@"\Asha256:[A-Fa-f0-9]{64}\z")||
                    !asset.TryGetProperty("size",out var length)||!length.TryGetInt64(out long size)||size is <=0 or >251658240)continue;
                recent=new(version,new(url,size,digest[7..]));break;
            }
        }
        return recent;
    }
}

// Only official release assets are accepted. No cookies, automatic redirects,
// external downloader, credentials or HTML scraping. Each file is size-bounded.
internal static class GitHubFiles
{
    static readonly HttpClient client=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){
        Timeout=TimeSpan.FromSeconds(25),MaxResponseContentBufferSize=3*1024*1024};
    static GitHubFiles(){client.DefaultRequestHeaders.UserAgent.ParseAdd("ARK-Lite/"+ReleaseNumber.Current.Label);}
    internal static async Task<LiteRelease?> Latest(CancellationToken token)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var json=await client.GetStringAsync("https://api.github.com/repos/"+LiteRelease.Repository+"/releases?per_page=20",timeout.Token).ConfigureAwait(false);
        return LiteRelease.Find(json);
    }
    internal static bool AssetHost(Uri uri)=>uri.IsAbsoluteUri&&uri.Scheme=="https"&&uri.IsDefaultPort&&uri.UserInfo==""&&
        uri.Host is "release-assets.githubusercontent.com" or "objects.githubusercontent.com" or "github-releases.githubusercontent.com";
    internal static void Verify(Stream data,string hash,long expected)
    {
        if(data.Length!=expected||!Convert.ToHexString(SHA256.HashData(data)).Equals(hash,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(L.S("Проверка файла не пройдена. Загрузка отменена."));
    }
    internal static async Task Download(RemoteFile file,string target,Job job)
    {
        if(!file.Url.StartsWith("https://github.com/"+LiteRelease.Repository+"/releases/download/",StringComparison.Ordinal)
            &&file!=FrameMonitor.Package)throw new InvalidDataException();
        PathRules.CheckNoLinks(target);
        Storage.RequireSpace(target,file.Size,64L<<20);
        string pending=target+"."+Guid.NewGuid().ToString("N")+".part";
        bool created=false;
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(job.Token);
        timeout.CancelAfter(TimeSpan.FromMinutes(25));
        var token=timeout.Token;
        try{
            using var origin=await client.GetAsync(file.Url,HttpCompletionOption.ResponseHeadersRead,token);
            Uri? redirect=origin.Headers.Location;
            bool moved=(int)origin.StatusCode is 301 or 302 or 303 or 307 or 308;
            if(moved&&(redirect==null||!AssetHost(redirect)))throw new InvalidDataException(L.S("Неизвестный адрес загрузки."));
            using var redirected=moved?await client.GetAsync(redirect,HttpCompletionOption.ResponseHeadersRead,token):null;
            var response=redirected??origin;response.EnsureSuccessStatusCode();
            if(response.Content.Headers.ContentLength is long length&&length!=file.Size)throw new InvalidDataException(L.S("Размер файла изменился."));
            await using var stream=await response.Content.ReadAsStreamAsync(token);
            await using(var output=new FileStream(pending,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,131072,true)){
                created=true;
                var bytes=new byte[131072];long done=0;
                while(true){
                    await job.WaitAsync(token);
                    int n=await stream.ReadAsync(bytes,token);
                    if(n==0)break;
                    if((done+=n)>file.Size)throw new InvalidDataException(L.S("Размер файла изменился."));
                    await output.WriteAsync(bytes.AsMemory(0,n),token);
                    if(job.Due)job.Report(new(L.S("Загрузка с GitHub"),Path.GetFileName(target),done,file.Size));
                }
                await output.FlushAsync(token);output.Position=0;
                Verify(output,file.Hash,file.Size);
            }
            token.ThrowIfCancellationRequested();
            File.Move(pending,target);created=false;
        }catch(Exception e)when((e is HttpRequestException or OperationCanceledException)&&!job.Token.IsCancellationRequested){
            throw new IOException(L.S("Нет ответа от GitHub. Проверь сеть и повтори попытку."),e);
        }finally{
            if(created)try{File.Delete(pending);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
}
