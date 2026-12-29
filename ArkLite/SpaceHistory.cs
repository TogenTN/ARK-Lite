using System.Windows;
using static ArkLite.Ui;
namespace ArkLite;

// Only a full inventory is comparable to a full inventory. In particular the
// estimate on the home page and the compression journal are never mixed in.
internal sealed record DiskPoint(DateTime Utc,long Disk,long Plain,long[] Parts,Dictionary<string,long> Maps,uint Build=0,long Journal=0)
{
    internal static DiskPoint From(SpaceReport s,DateTime utc)
    {
        if(s.Skipped!=0||s.Files<1)throw new InvalidDataException();
        var parts=Enum.GetValues<Area>().Select(k=>s.Groups.Where(g=>g.Category==k).Sum(g=>g.Bytes)).ToArray();
        var maps=s.Groups.Where(g=>g.Category==Area.Maps).ToDictionary(g=>g.Name,g=>g.Bytes);
        var point=new DiskPoint(utc,s.OnDisk,s.Plain,parts,maps);
        if(!point.Valid)throw new InvalidDataException();
        return point;
    }
    internal bool SameGame(uint build,long journal)=>Build==build&&Journal==journal;
    // Keep the v1 history format readable by older launchers. Previously the
    // stamp contained only the journal mtime. Bind new samples to the selected
    // branch and all Steam manifests, including DLC-only changes. Bit 62
    // separates the new stamp from every possible DateTime tick count.
    internal static long Stamp(Installed game,long journal)
    {
        var bytes=SHA256.HashData(Encoding.UTF8.GetBytes(game.Mark+"|"+journal.ToString(CultureInfo.InvariantCulture)));
        return (System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(bytes)&long.MaxValue)|(1L<<62);
    }
    internal long Saved=>Math.Max(0,Plain-Disk);
    internal bool Valid=>Utc.Kind==DateTimeKind.Utc&&Utc.Year>=2000&&Utc<=DateTime.UtcNow.AddDays(1)&&Journal>=0&&Disk is >=0 and <(1L<<56)&&Plain is >=0 and <(1L<<56)&&
        Parts is {Length:4}&&Parts.All(b=>b>=0&&b<=Disk)&&Parts.Sum()==Disk&&Maps is {Count:<=32}&&
        Maps.All(p=>(p.Key==""||Worlds.All.Any(w=>w.Label==p.Key))&&p.Value>=0&&p.Value<=Disk)&&Maps.Values.Sum()==Parts[(int)Area.Maps];
    internal (string Name,long Bytes)[] DeltaMaps(DiskPoint older)=>Maps.Keys.Union(older.Maps.Keys)
        .Select(k=>(Name:k,Bytes:Maps.GetValueOrDefault(k)-older.Maps.GetValueOrDefault(k)))
        .Where(p=>p.Bytes!=0).OrderByDescending(p=>Math.Abs(p.Bytes)).ToArray();
}
internal sealed record DiskLog(DiskPoint[] Samples)
{
    internal const int Limit=12;
    internal static string Location(Library lib)=>Path.Combine(lib.Work,"disk-history-v1.json");
    internal static DiskLog Load(Library lib)
    {
        string file=Location(lib);
        PathRules.CheckNoLinks(file);
        if(!File.Exists(file))return new([]);
        var value=LocalStore.Read<DiskLog>(file,128*1024);
        if(value.Samples is not {Length:<=Limit}||value.Samples.Any(x=>x==null||!x.Valid))
            throw new InvalidDataException(L.S("История замеров недоступна."));
        return value;
    }
    internal static DiskLog Record(Library lib,SpaceReport report,uint build=0,long journal=0)
    {
        var previous=Load(lib);
        if(report.Skipped!=0||report.Files<1)return previous;
        var now=DiskPoint.From(report,DateTime.UtcNow) with{Build=build,Journal=journal};
        if(!now.Valid)throw new InvalidDataException();
        var next=new DiskLog(previous.Samples.Prepend(now).Take(Limit).ToArray());
        LocalStore.Save(Location(lib),next);
        return next;
    }
}

internal sealed partial class Launcher
{
    DiskLog? lastInventory;
    DiskPoint? MeasuredFolder(Installed game)
    {
        var point=lastInventory?.Samples.FirstOrDefault();
        if(point==null||game.Flags!=4)return null;
        return point.SameGame(game.Build,preview?0:DiskPoint.Stamp(game,LogStamp(game.Lib)))?point:null;
    }
    bool historyUnavailable;
    static string DeltaSize(long change)=>change==0?"—":(change>0?"+":"−")+Catalog.SimpleSize(Math.Abs(change));
    static DiskLog ExampleLog(){
        var now=DiskPoint.From(ExampleSpace,DateTime.UtcNow) with{Build=19239750};
        var parts=now.Parts.ToArray();parts[0]+=2_500_000_000;parts[1]-=8_000_000_000;
        var maps=new Dictionary<string,long>(now.Maps);maps["Lost Island"]-=8_000_000_000;
        return new([now,now with{Utc=now.Utc.AddDays(-7),Disk=now.Disk-5_500_000_000,Parts=parts,Maps=maps}]);
    }
    void HistoryView(DiskLog log,Action back,int olderIndex=1)
    {
        var items=log.Samples;
        string Stamp(DiskPoint x)=>x.Utc.ToLocalTime().ToString("dd.MM.yyyy  HH:mm:ss",L.Culture);
        var c=Dialog(L.S("История замеров"),752,667,back);
        if(items.Length==0){
            c.Para(L.S("Первый полный замер станет точкой отсчёта."),30,99,673,95);
        }else{
            var now=items[0];
            c.T(L.S("Последний замер")+"   ·   "+Stamp(now),31,72,689,15,Sub);
            c.Box(30,109,692,103,Card,12,Line);
            c.T(L.S("На диске"),51,122,294,15,Sub);
            c.T(Catalog.SimpleSize(now.Disk),49,148,284,28,Text,700);
            c.T(L.S("Экономия места"),386,122,302,15,Sub);
            c.T(Catalog.SimpleSize(now.Saved),385,148,304,28,Mint,700);
            if(items.Length<2){
                c.Icon("disk",353,271,45,Mint);
                c.T(L.S("Первый замер сохранён"),34,350,682,24,Text,650,TextAlignment.Center);
                c.Para(L.S("После обновления или сжатия измерь папку ещё раз. Здесь появится разница по картам, модам и сохранениям."),71,404,620,126,16,Sub);
            }else{
                var old=items[olderIndex];
                var change=now.Disk-old.Disk;
                c.T(L.S("Сравнить с"),31,241,140,16,Sub,600);
                var pick=c.SelectOne("",items.Skip(1).Select(Stamp).ToArray(),olderIndex-1,170,225,282);
                pick.SelectionChanged+=(_,_)=>{if(pick.SelectedIndex>=0)HistoryView(log,back,pick.SelectedIndex+1);};
                c.T(change==0?L.S("Без изменений"):DeltaSize(change),462,237,257,21,change>0?Gold:Mint,650,TextAlignment.Right);
                string[] names=[L.S("Основная игра и общее"),L.S("Карты"),L.S("Моды Steam"),L.S("Сохранения")];
                long peak=Enumerable.Range(0,4).Max(i=>Math.Abs(now.Parts[i]-old.Parts[i]));
                for(int i=0;i<4;i++){
                    double y=303+47*i;
                    long delta=now.Parts[i]-old.Parts[i];
                    string tint=delta>0?Gold:delta<0?Mint:Muted;
                    c.T(names[i],31,y,240,16,Text,550);
                    c.Box(284,y+9,224,6,Line,3);
                    if(delta!=0)c.Box(284,y+9,Math.Max(3,224d*Math.Abs(delta)/peak),6,tint,3);
                    c.T(DeltaSize(delta),518,y,201,16,tint,650,TextAlignment.Right);
                }
                var maps=now.DeltaMaps(old);
                if(maps.Length>0){
                    var top=maps[0];
                    string name=top.Name==""?L.S("Другие карты"):top.Name;
                    c.T(L.S("Больше всего изменилась карта")+"   ·   "+name+"    "+DeltaSize(top.Bytes),31,498,686,15,Text,600);
                }
                c.T(L.S("До 12 полных замеров этой установки. Данные хранятся на ПК."),31,540,684,14,Sub);
            }
        }
        c.Rule(30,574,690);
        c.Action(L.S("Назад"),30,595,180,47,back,"back");
        if(installed is {} game)c.Action(L.S("Измерить папку"),444,595,278,47,()=>MeasureFolder(game),"scan",true);
    }
}
