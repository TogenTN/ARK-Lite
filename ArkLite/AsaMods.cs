using System.Text.RegularExpressions;
namespace ArkLite;

// Client installation and entitlement checks stay in the in-game CurseForge browser.
// The server consumes ordered CurseForge project IDs, never Workshop IDs or plugin text.
internal sealed record AsaMod(uint Project,uint Version,string Name,long Bytes,bool Cosmetic,bool VerifiedName);
internal sealed record AsaModScan(AsaMod[] Items,int Skipped,int OldCopies)
{
    internal int Missing(IEnumerable<uint> ids)=>ids.Except(Items.Select(m=>m.Project)).Count();
    internal void CheckServer(IEnumerable<uint> ids)
    {
        var cosmetics=Items.Where(m=>m.Cosmetic).Select(m=>m.Project).ToHashSet();
        var id=ids.FirstOrDefault(cosmetics.Contains);
        if(id!=0)throw new InvalidDataException(L.F($"Мод {id} относится к косметике. Убери его из списка сервера."));
    }
}

internal static class AsaModList
{
    internal const string Site="https://www.curseforge.com/ark-survival-ascended/mods";
    internal const string Relative=@"ShooterGame\Binaries\Win64\ShooterGame\Mods\83374";
    internal static string Folder(AsaInstall game)=>Path.Combine(game.Root,Relative);
    internal static uint[] Parse(string text)
    {
        // Accept a single server option copied from a batch file. No command line is executed.
        text=text.Trim();
        if(text.StartsWith("-mods=",StringComparison.OrdinalIgnoreCase)){
            text=text[6..].Trim();
            if(text.Length>=2&&text[0]=='"'&&text[^1]=='"')text=text[1..^1].Trim();
        }
        var ids=Verified.Mods(text);
        if(ids.Length==0||ids.Any(id=>id>int.MaxValue))throw new InvalidDataException(L.S("Укажи числовые ID модов через запятую."));
        return ids.Select(x=>(uint)x).ToArray();
    }
    static bool Number(string s,out uint result)=>uint.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out result)&&
        result>0&&s==result.ToString(CultureInfo.InvariantCulture);
    internal static AsaModScan Read(AsaInstall game,CancellationToken ct,bool quiet=false)
    {
        if(!game.Lib.IsAsa)throw new InvalidDataException();
        ct.ThrowIfCancellationRequested();
        var path=Folder(game);PathRules.CheckNoLinks(path);
        if(!Directory.Exists(path))return new([],0,0);
        int skipped=0,versions=0;
        var found=new Dictionary<uint,AsaMod>();
        var folders=new DirectoryInfo(path).EnumerateDirectories().Take(5000).ToArray();
        var results=new AsaMod?[folders.Length];
        void InspectOne(int i)
        {
            ct.ThrowIfCancellationRequested();
            var entry=folders[i];
            var split=entry.Name.Split('_');
            if(split.Length!=2||!Number(split[0],out uint project)||project>int.MaxValue||!Number(split[1],out uint version)||
                entry.Attributes.HasFlag(FileAttributes.ReparsePoint))return;
            try{results[i]=Inspect(entry,project,version,ct);}
            catch(Exception ex)when(ex is IOException or InvalidDataException or JsonException or Win32Exception or UnauthorizedAccessException or ArgumentException){}
        }
        int workers=!quiet&&folders.Length>=8&&PackPlan.Detect(path)==DriveClass.Solid?
            Math.Clamp(Environment.ProcessorCount/2,1,4):1;
        if(workers==1){for(int i=0;i<folders.Length;i++)InspectOne(i);}
        else Parallel.For(0,folders.Length,new ParallelOptions{MaxDegreeOfParallelism=workers,CancellationToken=ct},InspectOne);
        // A broken newer version must not hide the last working version.
        foreach(var row in results){
            if(row==null){skipped++;continue;}
            if(found.TryGetValue(row.Project,out var old)){
                versions++;
                if(old.Version>=row.Version)continue;
            }
            found[row.Project]=row;
        }
        ct.ThrowIfCancellationRequested();
        return new(found.Values.OrderBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ToArray(),skipped,versions);
    }
    static AsaMod Inspect(DirectoryInfo entry,uint id,uint version,CancellationToken ct)
    {
        long size=0;
        var paths=new Stack<(DirectoryInfo,int)>();paths.Push((entry,0));
        int count=0;
        FileInfo? descriptor=null;
        while(paths.TryPop(out var item)){
            ct.ThrowIfCancellationRequested();PathRules.CheckNoLinks(item.Item1.FullName);
            foreach(var f in item.Item1.EnumerateFileSystemInfos()){
                if(++count>60000||item.Item2>18||f.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new InvalidDataException();
                if(f is DirectoryInfo dir){paths.Push((dir,item.Item2+1));continue;}
                var file=(FileInfo)f;
                size=checked(size+file.Length);
                if(f.Extension.Equals(".uplugin",StringComparison.OrdinalIgnoreCase)&&item.Item2<=2&&file.Length is >0 and <=1048576)
                    descriptor??=file;
            }
        }
        if(size==0)throw new InvalidDataException();
        string name="CurseForge #"+id.ToString(CultureInfo.InvariantCulture);
        if(descriptor==null)return new(id,version,name,size,false,false);
        using var f1=SingleFile.OpenStable(descriptor.FullName,out _,true);
        if(f1.Length>1048576)throw new InvalidDataException();
        using var json=JsonDocument.Parse(f1,new JsonDocumentOptions{MaxDepth=22,AllowTrailingCommas=true,CommentHandling=JsonCommentHandling.Skip});
        string Read(string key)=>json.RootElement.ValueKind==JsonValueKind.Object&&json.RootElement.TryGetProperty(key,out var value)&&value.ValueKind==JsonValueKind.String?
            value.GetString()??"":"";
        string description=Read("Description");
        var marker=Regex.Match(description,@"(?:&|\b)cf_ugcID=([0-9]+)",RegexOptions.CultureInvariant|RegexOptions.NonBacktracking);
        if(marker.Success&&marker.Groups[1].Value!=id.ToString(CultureInfo.InvariantCulture))throw new InvalidDataException();
        var label=Verified.Visible(Read("FriendlyName"),100).Trim();
        bool cosmetic=description.Contains("custom cosmetic",StringComparison.OrdinalIgnoreCase)||
            Read("Category").Contains("cosmetic",StringComparison.OrdinalIgnoreCase);
        return new(id,version,label.Length>0?label:name,size,cosmetic,label.Length>0);
    }
}

internal sealed class AsaModDraft
{
    internal readonly List<uint> Order;
    internal AsaModDraft(uint[] ids){Order=new((AsaProfile.Initial with{Mods=ids}).Checked().Mods);}
    internal void Toggle(uint id)
    {
        if(Order.Remove(id))return;
        if(id==0||id>int.MaxValue||Order.Count>=200)throw new InvalidDataException(L.S("Слишком много модов. Поддерживается до 200 ID."));
        Order.Add(id);
    }
    internal void Move(uint id,int direction)
    {
        int was=Order.IndexOf(id),next=was+direction;
        if(was<0||next<0||next>=Order.Count||direction is not (-1 or 1))return;
        (Order[was],Order[next])=(Order[next],Order[was]);
    }
    internal void Replace(string text,AsaModScan? inventory=null)
    {
        uint[] ids=string.IsNullOrWhiteSpace(text)?[]:AsaModList.Parse(text);
        inventory?.CheckServer(ids);
        Order.Clear();Order.AddRange(ids);
    }
    internal string List=>string.Join(',',Order);
    internal AsaMod[] Filter(AsaModScan inventory,bool selected,string search,bool biggest)
    {
        var known=inventory.Items.ToDictionary(x=>x.Project);
        IEnumerable<AsaMod> source=selected?
            Order.Select(id=>known.GetValueOrDefault(id)??new AsaMod(id,0,"CurseForge #"+id,0,false,false)):
            biggest?inventory.Items.OrderByDescending(x=>x.Bytes):inventory.Items;
        return source.Where(x=>x.Name.Contains(search,StringComparison.CurrentCultureIgnoreCase)||
            x.Project.ToString(CultureInfo.InvariantCulture).Contains(search,StringComparison.Ordinal)).ToArray();
    }
}
