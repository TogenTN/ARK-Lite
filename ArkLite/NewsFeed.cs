using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;

namespace ArkLite;

internal sealed record NewsPost(ulong Id,DateTime Stamp,string Title,string Body)
{
    internal string Address=>"https://store.steampowered.com/news/externalpost/steam_community_announcements/"+
        Id.ToString(CultureInfo.InvariantCulture);
}

internal static class NewsFeed
{
    static readonly HttpClient Http=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,
        AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate}){Timeout=TimeSpan.FromSeconds(10)};
    const int Limit=512*1024;
    static readonly Regex Tags=new(@"\{STEAM_CLAN_IMAGE\}\S*|https?://\S+|<[^>]*>|\[[^\]]*\]|[\p{Cc}\p{Cf}]",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.NonBacktracking,TimeSpan.FromMilliseconds(130));
    static readonly Regex Gaps=new(@"\s+",RegexOptions.CultureInvariant|RegexOptions.NonBacktracking);
    static string Plain(string source,int length)
    {
        var decoded=WebUtility.HtmlDecode(source[..Math.Min(source.Length,5000)]);
        string plain=Gaps.Replace(Tags.Replace(decoded," ")," ").Trim();
        if(plain.Length<=length)return plain;
        if(char.IsHighSurrogate(plain[length-1]))length--;
        return plain[..length].TrimEnd()+'…';
    }
    static readonly Regex Breaks=new(@"(?:\r?\n\s*)+|\[/?(?:h[1-6]|list|olist|p|hr|\*)\]|<br\s*/?>|</p>",
        RegexOptions.CultureInvariant|RegexOptions.NonBacktracking|RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(130));
    static string Summary(string value)
    {
        var content=Breaks.Split(value[..Math.Min(5000,value.Length)]);
        var lines=content.Select(line=>Plain(line,1900)).Where(x=>x.Length>0);
        var combined=string.Join("\n\n",lines);
        if(combined.Length<=1900)return combined;
        return combined[..(char.IsHighSurrogate(combined[1899])?1899:1900)].TrimEnd()+'…';
    }
    static string Field(JsonElement item,string key)=>item.TryGetProperty(key,out var value)&&
        value.ValueKind==JsonValueKind.String?value.GetString()!:"";
    static long Number(JsonElement item,string key)=>item.TryGetProperty(key,out var value)&&
        value.ValueKind==JsonValueKind.Number&&value.TryGetInt64(out var n)?n:0;
    internal static NewsPost[] Parse(byte[] data,uint app)
    {
        if(app is not (Catalog.App or AsaInstall.Id)||data.Length>Limit)throw new InvalidDataException();
        using var doc=JsonDocument.Parse(data,new JsonDocumentOptions{MaxDepth=12,AllowDuplicateProperties=false});
        if(doc.RootElement.ValueKind!=JsonValueKind.Object||!doc.RootElement.TryGetProperty("appnews",out var root)||
           root.ValueKind!=JsonValueKind.Object||Number(root,"appid")!=app||
           !root.TryGetProperty("newsitems",out var list)||list.ValueKind!=JsonValueKind.Array)throw new InvalidDataException();
        List<NewsPost> result=[];
        foreach(var item in list.EnumerateArray().Take(24)){
            if(item.ValueKind!=JsonValueKind.Object||Number(item,"appid")!=app||
                Field(item,"feedname")!="steam_community_announcements"||
                !ulong.TryParse(Field(item,"gid"),NumberStyles.None,CultureInfo.InvariantCulture,out var gid)||
                gid==0||result.Any(x=>x.Id==gid))continue;
            var utc=Number(item,"date");
            if(utc is <1 or >253402214399)continue;
            var title=Plain(Field(item,"title"),155);
            if(title.Length==0)continue;
            result.Add(new(gid,DateTimeOffset.FromUnixTimeSeconds(utc).UtcDateTime,title,Summary(Field(item,"contents"))));
        }
        return result.OrderByDescending(x=>x.Stamp).Take(12).ToArray();
    }
    internal static async Task<NewsPost[]> Fetch(uint app,CancellationToken token)
    {
        if(app is not (Catalog.App or AsaInstall.Id))throw new ArgumentOutOfRangeException(nameof(app));
        using var ct=CancellationTokenSource.CreateLinkedTokenSource(token);
        ct.CancelAfter(TimeSpan.FromSeconds(12));
        using var request=new HttpRequestMessage(HttpMethod.Get,
            $"https://api.steampowered.com/ISteamNews/GetNewsForApp/v2/?appid={app}&feeds=steam_community_announcements&count=12&maxlength=2500&format=json");
        request.Headers.UserAgent.ParseAdd("ARK-Lite/2.8");
        using var response=await Http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if(response.Content.Headers.ContentLength>Limit)throw new InvalidDataException();
        await response.Content.LoadIntoBufferAsync(Limit,ct.Token).ConfigureAwait(false);
        return Parse(await response.Content.ReadAsByteArrayAsync(ct.Token).ConfigureAwait(false),app);
    }
}
