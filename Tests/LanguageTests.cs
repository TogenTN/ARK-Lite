using ArkLite;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Text.RegularExpressions;
internal static partial class Program
{
    static void LanguageTests(string[] selected)
    {
        L.Strict=true;
        var app=ArkLite.Program.CreateApp();
        var ui=new Launcher(true);
        var issues=new HashSet<string>();
        int screens=0;bool full=selected.Length==0;
        var codes=L.All.Where(l=>full||selected.Contains(l.Id)).ToList();
        Assert(L.Entries.Count>900,"locale file embedded");
        foreach(var pair in L.Entries){
            Assert(pair.Value.Length==5&&pair.Value.All(v=>v.Length>0&&v.Count(c=>c=='~')==pair.Key.Count(c=>c=='~')),"localization consistency "+pair.Key);
            if(full&&pair.Key!="Русский"&&pair.Key!="Українська")
                Assert(pair.Value.Skip(2).All(v=>!Regex.IsMatch(v,@"[\u0400-\u04ff]")),"no untranslated text "+pair.Key);
        }
        foreach(var lang in codes){
            L.Select("ru");ui.Example(33);
            Layout();
            var select=Children<Button>(ui.Page).Single(b=>b.IsEnabled&&(string)b.Tag==lang.Native);
            select.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(L.Code==lang.Id,"switch "+lang.Id);
            for(int i=0;i<Launcher.ExampleCount;i++){
                ui.Example(i);
                Layout();
                Assert(Children<Button>(ui.Page).Any(b=>(string)b.Tag=="Language"),"globally available");
                Assert(Children<TextBlock>(ui.Page).Any(t=>t.Text==lang.Id.ToUpperInvariant()),"indicator");
                if(i is 34 or 37 or 65 or 66 or 67 or 70 or 71 or 85 or 86 or 91 or 92 or 93 or 98 or 195 or 200 or 201 or 210 or 211 or 212){
                    var text=string.Join(' ',Children<TextBlock>(ui.Page).Select(t=>t.Text));
                    Assert(!Regex.IsMatch(text,@"XPRESS|LZX|AUTO|[MG]iB|[МГ][иі]Б"),"plain language on "+lang.Id+" "+i);
                    Assert(text.Contains(L.S("Для сжатия и запуска локального сервера вход в Steam не нужен.")),"Steam notice "+lang.Id+" "+i);
                }
                if(full&&lang.Id is not "ru" and not "uk"){
                    var untranslated=Children<TextBlock>(ui.Page).Where(t=>Regex.IsMatch(t.Text,@"[\u0400-\u04ff]")&&t.Text!="Русский"&&t.Text!="Українська");
                    foreach(var t in untranslated)issues.Add("cyrillic "+lang.Id+" "+i+" "+t.Text);
                }
                foreach(var t in Children<TextBlock>(ui.Page)){
                    if(t.Text==""||t.FontSize<8||double.IsNaN(t.Width)||t.Width<5)continue;
                    var measure=new TextBlock{FontFamily=t.FontFamily,Text=t.Text,FontSize=t.FontSize,FontWeight=t.FontWeight,TextWrapping=t.TextWrapping,LineHeight=t.LineHeight};
                    measure.Measure(new Size(t.TextWrapping==TextWrapping.Wrap?t.Width:double.PositiveInfinity,double.PositiveInfinity));
                    if(measure.DesiredSize.Width>t.Width+1||measure.DesiredSize.Height>t.Height+2)
                        issues.Add($"clip {lang.Id} {i} {measure.DesiredSize.Width:0}x{measure.DesiredSize.Height:0} / {t.Width:0}x{t.Height:0} {t.Text.Replace('\n',' ').Trim()[..Math.Min(90,t.Text.Trim().Length)]}");
                }
                if(i>=72||i is 0 or 34 or 35 or 27 or 37 or 42 or 36 or 52 or 53 or 54 or 57 or 61 or 66 or 67 or 70 or 71||i==33&&lang.Id=="uk"||i==14&&lang.Id=="en"||i==15&&lang.Id=="es")
                    Snap(ui.Page,(int)Ui.W,(int)ui.Page.Height,"view-"+lang.Id+i+".png");
                if(i==5){
                    var about=Children<Button>(ui.Page).Single(b=>b.IsEnabled&&(string)b.Tag==L.S("О программе и лицензии"));
                    about.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Layout();
                    Assert(Children<TextBlock>(ui.Page).Any(t=>t.Text.Contains(ReleaseNumber.Current.Tag)),"actual version in About "+lang.Id);
                    Snap(ui.Page,(int)Ui.W,(int)ui.Page.Height,"view-"+lang.Id+"-about.png");
                }
                if(i==34)Assert(Children<TextBlock>(ui.Page).Any(t=>t.Text==ReleaseNumber.Current.Badge),"version badge "+lang.Id);
                if(i==83){
                    Assert(Children<TextBlock>(ui.Page).Any(t=>t.Text.Contains(ReleaseNumber.Current.Tag)),"update version "+lang.Id);
                    Assert(Children<Button>(ui.Page).Any(b=>b.IsEnabled&&(string)b.Tag==L.S("Установить рядом")),"newer release offered "+lang.Id);
                }
                if(i is 91 or 92 or 93 or 98){
                    Assert(Children<Button>(ui.Page).Any(b=>b.IsEnabled&&(string)b.Tag==L.S("Продолжить")),"quick return "+lang.Id);
                    Assert(Children<Button>(ui.Page).Any(b=>b.IsEnabled&&(string)b.Tag==L.S("Играть")),"Steam still available "+lang.Id);
                }
                if(i==83)Assert(Children<Button>(ui.Page).Any(b=>b.IsEnabled&&(string)b.Tag==L.S("Обновить и перезапустить")),"in place update "+lang.Id);
                screens++;
            }
        }
        File.WriteAllLines("locale-issues.txt",issues);
        Console.WriteLine("PASS "+checks+" localization assertions. "+screens+" screens. Layout notes "+issues.Count);
        void Layout(){
            ui.Page.Measure(new Size(Ui.W,ui.Page.Height));ui.Page.Arrange(new Rect(0,0,Ui.W,ui.Page.Height));ui.Page.UpdateLayout();
        }
        app.Shutdown();
    }
}
