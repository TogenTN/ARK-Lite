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
        var p = relative.Split('\\','/');
        if(p.Length<3 || !p[0].Equals("ShooterGame",StringComparison.OrdinalIgnoreCase))
            return (Area.Base,"");
        if(p[1].Equals("Saved",StringComparison.OrdinalIgnoreCase))
            return p[2].ToLowerInvariant() switch {
                "logs" or "crashes" or "config" or "screenshots" => (Area.Base,""),
                _ => (Area.Saves,"")
            };
        if(p[1].ToLowerInvariant() is not ("content" or "seekfreecontent"))return (Area.Base,"");
        bool mods=p[2].Equals("Mods",StringComparison.OrdinalIgnoreCase);
        bool maps=p[2].Equals("Maps",StringComparison.OrdinalIgnoreCase);
        var key=(mods||maps)&&p.Length>3?p[3]:p[2];
        key=Path.GetFileNameWithoutExtension(key);
        if(key.StartsWith("TheIsland",StringComparison.OrdinalIgnoreCase))key="TheIsland";
        if(key.Equals("FjordurOfficial",StringComparison.OrdinalIgnoreCase))key="Fjordur";
        if(key.Equals("Genesis2",StringComparison.OrdinalIgnoreCase))key="Gen2";
        if(key.EndsWith("_P",StringComparison.OrdinalIgnoreCase))key=key[..^2];
        if(names.TryGetValue(key,out var name))return (Area.Maps,name);
        if(mods)return (Area.Mods,"");
        if(maps)return (Area.Maps,"");
        return (Area.Base,"");
    }
    internal void Add(string relative, long bytes)
    {
        var key=Locate(relative);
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
