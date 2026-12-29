using ArkLite;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
internal static partial class Program
{
    static void Snap(FrameworkElement root,int width,int height,string name)
    {
        root.Measure(new Size(width,height));
        root.Arrange(new Rect(0,0,width,height));
        root.UpdateLayout();
        var frame=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        frame.Render(root);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(frame));
        using var stream=File.Create(name);png.Save(stream);
    }
    static void Preview()
    {
        var app=ArkLite.Program.CreateApp();
        var ui=new Launcher(true);
        for(int i=0;i<Launcher.ExampleCount;i++){
            ui.Example(i);Snap(ui.Page,(int)Ui.W,(int)ui.Page.Height,"view-"+i+".png");
        }
        var c=new Canvas{Background=Ui.B(Ui.Bg),Width=128,Height=128};
        c.Logo(12,10,104);Snap(c,128,128,"icon.png");
        var iconData=File.ReadAllBytes("icon.png");
        using(var writer=new BinaryWriter(File.Create("icon.ico"))){
            writer.Write((short)0);writer.Write((short)1);writer.Write((short)1);
            writer.Write((byte)128);writer.Write((byte)128);writer.Write((byte)0);writer.Write((byte)0);
            writer.Write((short)1);writer.Write((short)32);writer.Write(iconData.Length);writer.Write(22);writer.Write(iconData);
        }
        app.Shutdown();
    }
}
