using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static ArkLite.Ui;
namespace ArkLite;

internal static class BenchmarkCard
{
    internal static string[] Labels=>[L.S("На диске"),L.S("Загрузка карты"),L.S("Средний FPS"),L.S("Пик памяти ARK")];
    internal static string[] Values(BenchSample? s)=>s==null?["—","—","—","—"]:[
        Catalog.SimpleSize(s.Disk),L.F($"{s.LoadSeconds:0.0} с"),
        s.Fps?.ToString("0.0",L.Culture)??"—",Catalog.SimpleSize(s.PeakRam)];
    internal static string Name(BenchSample s)=>Worlds.Get(s.Map).Label+"   ·   "+s.Version;
    internal static string Difference(BenchPair pair)
    {
        if(!pair.Both)return L.S("Сделай два замера");
        long delta=pair.Before!.Disk-pair.After!.Disk;
        return (delta>0?"−":delta<0?"+":"")+Catalog.SimpleSize(Math.Abs(delta))+"   /   "+
            ((-100d*delta)/pair.Before.Disk).ToString("+0.0;-0.0;0.0",L.Culture)+"%";
    }
    internal static Canvas Create(BenchPair pair,bool example=false)
    {
        if(!pair.Both)throw new InvalidOperationException();
        var before=pair.Before!;var after=pair.After!;
        var labels=Labels;var first=Values(before);var second=Values(after);
        var c=new Canvas{Width=1000,Height=710,Background=B(Bg)};
        c.Scene(Worlds.Index(Worlds.Get(after.Map).Depot),0,0,1000,215,0);
        c.Box(0,0,1000,215,"Transparent",0).Background=new LinearGradientBrush(B("#66101B28").Color,B("#F60D131B").Color,90);
        c.Box(40,31,254,45,Ink,8);
        c.T("ARK LITE",55,35,125,24,Mint,800,face:Heavy);
        c.T(ReleaseNumber.Current.Badge,186,40,96,19,Text,700,TextAlignment.Center);
        c.T(example?L.S("Пример данных"):after.When.ToLocalTime().ToString("d",L.Culture),460,39,494,19,Text,650,TextAlignment.Right);
        c.T(L.S("Тест в игре"),40,91,464,39,Text,700);
        c.T(Difference(pair),501,94,450,34,before.Disk>=after.Disk?Mint:Gold,650,TextAlignment.Right);
        c.T("ARK: Survival Evolved",42,152,467,21,Sub,500);
        c.T(L.S("На диске"),523,153,427,18,Sub,500,TextAlignment.Right);
        c.T(L.S("До"),312,222,292,21,Sub,650,TextAlignment.Right);
        c.T(L.S("После"),642,222,294,21,Mint,650,TextAlignment.Right);
        c.T(Name(before),300,260,304,18,Sub,500,TextAlignment.Right);
        c.T(Name(after),626,260,310,18,Sub,500,TextAlignment.Right);
        for(int i=0;i<labels.Length;i++){
            int y=307+i*67;
            c.Box(40,y,920,59,i%2==0?Card:"#111A25",10);
            c.T(labels[i],61,y+14,310,21,Text,550);
            c.T(first[i],370,y+11,234,24,Sub,600,TextAlignment.Right);
            c.T(second[i],683,y+11,253,24,Mint,650,TextAlignment.Right);
        }
        c.T(pair.Match?L.S("Время отмечено вручную · замер в игре 30 с"):L.S("Условия различаются или не проверены."),43,590,912,19,pair.Match?Sub:Gold,550);
        c.T("github.com/TogenTN/ARK-Lite",43,647,543,18,Mint,600);
        c.T(first[2]=="—"&&second[2]=="—"?L.S("Без замера FPS"):"FPS   /   PresentMon",599,647,353,18,Sub,600,TextAlignment.Right);
        return c;
    }
    internal static byte[] Png(BenchPair pair,bool example=false)
    {
        var c=Create(pair,example);
        c.Measure(new Size(c.Width,c.Height));c.Arrange(new Rect(0,0,c.Width,c.Height));c.UpdateLayout();
        var frame=new RenderTargetBitmap(1500,1065,144,144,PixelFormats.Pbgra32);
        frame.Render(c);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(frame));
        using var file=new MemoryStream();encoder.Save(file);return file.ToArray();
    }
}
