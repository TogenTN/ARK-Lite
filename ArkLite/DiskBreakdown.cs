using System.Windows;
using static ArkLite.Ui;
namespace ArkLite;

internal enum Area { Base, Maps, Mods, Saves }
internal sealed record FolderGroup(Area Category, string Name, long Bytes, int Files);
internal sealed class DiskBreakdown
{
    readonly Dictionary<(Area,string), (long Bytes, int Files)> parts = new();
    static readonly Dictionary<string,string> names = Worlds.All.ToDictionary(
        w => w.Code.Replace("_P","", StringComparison.OrdinalIgnoreCase), w => w.Label,
        StringComparer.OrdinalIgnoreCase);

    // Classify the actual location, not the Steam catalogue estimate. Shared assets
    // are counted exactly once. Workshop caches outside the ARK folder aren't included.
    internal static (Area,string) Locate(string relative)
    {
        const StringComparison ci=StringComparison.OrdinalIgnoreCase;
        ReadOnlySpan<char> path=relative;
        Span<Range> p=stackalloc Range[5];
        int count=path.SplitAny(p,"\\/");
        if(count<3||!path[p[0]].Equals("ShooterGame",ci))return (Area.Base,"");
        var second=path[p[1]];
        var third=path[p[2]];
        if(second.Equals("Saved",ci))
            return third.Equals("Logs",ci)||third.Equals("Crashes",ci)||third.Equals("Config",ci)||third.Equals("Screenshots",ci)
                ?(Area.Base,""):(Area.Saves,"");
        if(!second.Equals("Content",ci)&&!second.Equals("SeekFreeContent",ci))return (Area.Base,"");
        bool mods=third.Equals("Mods",ci);
        bool maps=third.Equals("Maps",ci);
        var key=Path.GetFileNameWithoutExtension((mods||maps)&&count>3?path[p[3]]:third);
        if(key.StartsWith("TheIsland",ci))key="TheIsland";
        if(key.Equals("FjordurOfficial",ci))key="Fjordur";
        if(key.Equals("Genesis2",ci))key="Gen2";
        if(key.EndsWith("_P",ci))key=key[..^2];
        if(names.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(key,out var name))return (Area.Maps,name);
        if(mods)return (Area.Mods,"");
        if(maps)return (Area.Maps,"");
        return (Area.Base,"");
    }
    internal void Add(string relative,long bytes)=>Add(Locate(relative),bytes);
    internal void Add((Area,string) key,long bytes)
    {
        var current=parts.GetValueOrDefault(key);
        parts[key]=(current.Bytes+bytes,current.Files+1);
    }
    internal FolderGroup[] Rows => parts.Select(x=>new FolderGroup(x.Key.Item1,x.Key.Item2,x.Value.Bytes,x.Value.Files))
        .OrderByDescending(x=>x.Bytes).ThenBy(x=>x.Name,StringComparer.Ordinal).ToArray();
}

internal sealed partial class Launcher
{
    void DiskTool()
    {
        if(installed is not {} game||!preview&&!game.Complete){NeedGame();return;}
        if(!preview){
            try{
                var log=DiskLog.Load(game.Lib);
                if(log.Samples.Length>0){HistoryView(log,Dismiss);return;}
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException or Win32Exception){}
        }
        MeasureFolder(game);
    }

    void DiskMapRows(SpaceReport report, int pageIndex)
    {
        var rows=report.Groups.Where(x=>x.Category==Area.Maps).ToArray();
        var c=Dialog(L.S("Папки карт"),705,629);
        c.Para(L.S("По расположению файлов. Общие ресурсы учтены в основной игре. Размеры могут отличаться от размера DLC в Steam."),30,72,642,69,15);
        int n=0;
        foreach(var row in rows.Skip(6*pageIndex).Take(6)){
            int y=152+n++*58;
            c.Box(30,y,646,51,Card,10);
            c.T(row.Name.Length>0?row.Name:L.S("Другие карты"),48,y+13,335,16,Text,600);
            c.T(Catalog.SimpleSize(row.Bytes),419,y+13,238,16,Mint,650,TextAlignment.Right);
        }
        c.Pager(pageIndex,rows.Length,6,487,515,p=>DiskMapRows(report,p));
        c.Action(L.S("Назад"),30,549,180,50,()=>ShowSpaceReport(report),"back");
    }

    void PaintDiskSections(System.Windows.Controls.Canvas c, SpaceReport result)
    {
        var totals=Enum.GetValues<Area>().Select(kind=>result.Groups.Where(r=>r.Category==kind).Sum(r=>r.Bytes)).ToArray();
        string[] captions=[L.S("Основная игра и общее"),L.S("Карты"),L.S("Моды Steam"),L.S("Сохранения")];
        string[] palette=[Mint,"#86B8FF",Gold,"#BD9DFF"];
        double x=31;
        for(int i=0;i<4;i++){
            double w=624d*totals[i]/Math.Max(result.OnDisk,1);
            if(w>0)c.Box(x,293,w,10,palette[i],Math.Min(4,w/2));
            x+=w;
            int line=323+i*41;
            c.Dot(35,line+7,9,palette[i]);
            if(i==1 && totals[i]>0) {
                var row=c.Hit(L.S("Папки карт"),52,line-6,396,36,()=>DiskMapRows(result,0)).Face();
                row.T(captions[i],6,6,291,16,Text,600);row.Icon("next",300,9,18,Mint);
            }else c.T(captions[i],58,line,390,16,Text,550);
            c.T(Catalog.SimpleSize(totals[i]),458,line,191,16,Text,600,TextAlignment.Right);
        }
    }
}
