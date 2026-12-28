namespace ArkLite;

// Only Steam Workshop IDs cross the clipboard boundary. Never follow user-supplied URIs.
internal static class ModInput
{
    internal const int Limit=200;
    internal static InvalidDataException Bad()=>new(L.S("Вставь ID или ссылку на мод из Мастерской Steam."));
    internal static bool Valid(ulong id)=>id is >0 and <=9999999999999999999UL;
    internal static ulong[] Ordered(IEnumerable<ulong> source)
    {
        var items=source.Distinct().Take(Limit+1).ToArray();
        if(items.Length>Limit)throw new InvalidDataException(L.S("Слишком много модов. Поддерживается до 200 ID."));
        if(items.Any(x=>!Valid(x)))throw Bad();
        return items;
    }
    internal static ulong[] Parse(string text)
    {
        if(text.Length>48000)throw Bad();
        var raw=text.Split([' ',',',';','\r','\n','\t'],StringSplitOptions.RemoveEmptyEntries);
        var items=new List<ulong>();
        foreach(string part in raw){
            string number=part;
            if(!part.All(char.IsAsciiDigit)){
                if(!Uri.TryCreate(part,UriKind.Absolute,out var url)||url.Scheme is not ("https" or "http")||
                   !url.IsDefaultPort||url.UserInfo.Length!=0||url.Host is not ("steamcommunity.com" or "www.steamcommunity.com")||
                   url.AbsolutePath.TrimEnd('/').ToLowerInvariant() is not ("/sharedfiles/filedetails" or "/workshop/filedetails"))
                    throw Bad();
                var fields=url.Query.TrimStart('?').Split('&').Where(s=>s.StartsWith("id=",StringComparison.OrdinalIgnoreCase)).ToArray();
                if(fields.Length!=1)throw Bad();
                number=fields[0][3..];
            }
            if(number.Length is <1 or >19||!number.All(char.IsAsciiDigit)||
               !ulong.TryParse(number,NumberStyles.None,CultureInfo.InvariantCulture,out ulong id)||!Valid(id))throw Bad();
            items.Add(id);
        }
        if(items.Count==0)throw Bad();
        return Ordered(items);
    }
    internal static ulong[] Expand(ulong[] ids,IReadOnlyDictionary<ulong,PublicMod> news)
    {
        var result=new List<ulong>();
        foreach(ulong id in Ordered(ids)){
            if(news.TryGetValue(id,out var d)&&d.Found){
                if(d.Id!=id||d.App!=Catalog.App||d.Unsupported)throw new InvalidDataException(L.S("Выбери обычный мод для ARK: Survival Evolved."));
                if(d.Collection){
                    if(d.Truncated||d.Children.Length==0)throw new InvalidDataException(L.S("Коллекция пуста или слишком велика. Добавь моды по отдельности."));
                    foreach(ulong child in d.Children){
                        if(child==id||news.TryGetValue(child,out var info)&&info.Found&&!info.Acceptable)
                            throw new InvalidDataException(L.S("В коллекции есть другой тип материалов. Добавь моды по отдельности."));
                        result.Add(child);
                    }
                    continue;
                }
            }
            result.Add(id);
        }
        return Ordered(result);
    }
}

internal enum ModSide { Solo, Server, Friend }
internal enum ModView { All, Active, Attention }
internal sealed class ModDraft
{
    internal ModSide Side {get;}
    internal ulong[] Source {get;}
    internal ulong[] Items {get;private set;}
    internal bool Dirty=>!Source.SequenceEqual(Items);
    internal ulong[] Added=>Items.Except(Source).ToArray();
    internal ulong[] Removed=>Source.Except(Items).ToArray();
    internal bool OrderChanged=>!Source.Intersect(Items).SequenceEqual(Items.Intersect(Source));
    readonly List<ulong[]> undo=[];
    internal bool CanUndo=>undo.Count>0;
    internal ModDraft(ModSide side,IEnumerable<ulong> current){
        Side=side;Source=ModInput.Ordered(current);Items=Source.ToArray();
    }
    internal void Replace(IEnumerable<ulong> ids)
    {
        if(Side==ModSide.Friend)throw new InvalidDataException(L.S("Набор друга доступен только для просмотра."));
        var next=ModInput.Ordered(ids);
        if(next.SequenceEqual(Items))return;
        if(undo.Count>=60)undo.RemoveAt(0);
        undo.Add(Items);Items=next;
    }
    internal void Toggle(ulong id)
    {
        if(Items.Contains(id))Replace(Items.Where(x=>x!=id));else Replace(Items.Append(id));
    }
    internal void Move(ulong id,int to)
    {
        if(!Items.Contains(id)||to<0||to>=Items.Length)return;
        var next=Items.ToList();next.Remove(id);next.Insert(to,id);Replace(next);
    }
    internal void Undo(){if(undo.Count>0){Items=undo[^1];undo.RemoveAt(undo.Count-1);}}
    internal ulong[] Visible(IEnumerable<ModState> local,IReadOnlyDictionary<ulong,PublicMod> news,string search,ModView filter)
    {
        string words=search.Trim();
        var disk=local.ToDictionary(m=>m.Id);
        var issues=ModCheck.Compare(Items,disk.Values.ToArray(),news);
        var needs=issues.Absent.Concat(issues.Outdated).Concat(issues.Wrong).ToHashSet();
        foreach(var id in Items)if(news.TryGetValue(id,out var item)&&(!item.Found||item.Children.Except(Items).Any()))needs.Add(id);
        var ids=filter switch{
            ModView.Active=>Items.AsEnumerable(),
            ModView.Attention=>Items.Where(needs.Contains),
            _=>Items.Concat(Source).Concat(disk.Keys).Distinct()
        };
        return ids.Where(id=>words.Length==0||id.ToString(CultureInfo.InvariantCulture).Contains(words)||
            (news.GetValueOrDefault(id)?.Title??"").Contains(words,StringComparison.OrdinalIgnoreCase)||
            (disk.GetValueOrDefault(id)?.Title??"").Contains(words,StringComparison.OrdinalIgnoreCase)).ToArray();
    }
}

internal sealed record ModPreset(string Name,ulong[] Ids);
internal sealed record ModShelf(int Format,ModPreset[] Sets)
{
    internal static readonly ModShelf Empty=new(1,[]);
    internal static string Location=>Path.Combine(LocalStore.Folder,"mod-sets-346110-v1.json");
    static bool Equal(string a,string b)=>string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    internal static ModShelf Read(string path)
    {
        if(!File.Exists(path))return Empty;
        var shelf=LocalStore.Read<ModShelf>(path);
        if(shelf.Format!=1||shelf.Sets==null||shelf.Sets.Length>40||
           shelf.Sets.Any(p=>p==null||p.Ids==null||p.Ids.Length>200||Verified.Label(p.Name)!=p.Name||!ModInput.Ordered(p.Ids).SequenceEqual(p.Ids))
           ||shelf.Sets.Select(p=>p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=shelf.Sets.Length)
            throw new InvalidDataException(L.S("Не удалось прочитать наборы модов."));
        return shelf;
    }
    internal ModShelf Change(string label,ulong[]? items)
    {
        string name=Verified.Label(label);
        var next=Sets.Where(s=>!Equal(s.Name,name)).ToList();
        if(items!=null)next.Insert(0,new(name,ModInput.Ordered(items)));
        if(next.Count>40)throw new InvalidDataException(L.S("Можно сохранить до 40 наборов."));
        return new(1,next.ToArray());
    }
}

internal static class SoloMods
{
    internal static ulong[] Read(string root)=>ReadDoc(new IniDoc(GameSettings.UserFile(root,false)));
    static ulong[] ReadDoc(IniDoc ini)
    {
        string? list=ini.Get(GameSettings.ServerSection,"ActiveMods")??ini.Get("/script/shootergame.shootergameusersettings","ActiveMods");
        return list=="0"?[]:Verified.Mods(list);
    }
    internal static void Apply(Installed game,ModDraft draft,IEnumerable<Library>? libraries=null)
    {
        if(draft.Side!=ModSide.Solo||!draft.Dirty)throw ModInput.Bad();
        void Check(){
            SteamFiles.EnsureQuiet(game);
            if(Workshop.TransferInProgress(libraries??[game.Lib],draft.Items))
                throw new IOException(L.S("Дождись обновления модов в Steam."));
        }
        Check();
        string root=game.Lib.Game;
        PathRules.RequireNtfs(root);
        var ini=new IniDoc(GameSettings.UserFile(root,false));
        if(!ReadDoc(ini).SequenceEqual(draft.Source))throw new IOException(L.S("INI изменился. Повтори настройку."));
        var ready=Workshop.Ready(root);
        if(draft.Items.Except(ready).Any())throw new InvalidDataException(L.S("Сначала установи недостающие моды в ARK."));
        ini.Change(new(GameSettings.ServerSection,"ActiveMods",string.Join(',',ModInput.Ordered(draft.Items))));
        Check();
        IniDoc.Commit("mods",ini);
    }
}
