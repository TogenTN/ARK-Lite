using ArkLite;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Net;
using System.Net.Sockets;

internal static partial class Program
{
    static void HelpAndHost28()
    {
        var start=new DateTime(2026,12,29,18,40,1,DateTimeKind.Utc);
        var now=start.AddMinutes(3);
        var test=new LocalServer(456,start.Ticks,"example");
        var other=new LocalServer(456,start.AddSeconds(3).Ticks,"example");
        string ready="[2026.12.29-18.42.38:856][228]Server has completed startup and is now advertising for join. (10.45GB Mem)";
        Assert(HostStatus.ReadyLine(ready,start,now),"ASA ready timestamp");
        Assert(!HostStatus.ReadyLine(ready,now,now),"old log on restart");
        Assert(!HostStatus.ReadyLine(ready,start,start.AddSeconds(30)),"future log");
        Assert(!HostStatus.ReadyLine(ready.Replace("[228]","[228]Chat: "),start,now),"no player quotes");
        Assert(!HostStatus.ReadyLine("Full Startup: 13.87 seconds",start,now),"initialization is not map readiness");
        bool Seen(string lines){
            using var log=new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes(lines));
            return HostStatus.StartupSeen(log,start,now);
        }
        var noise=new string('x',640*1024)+"\r\n";
        Assert(Seen("\uFEFF"+ready+"\r\n"+noise),"event retained after long server log");
        Assert(Seen(noise+ready),"new event after extensive mod logs");
        Assert(Seen(new string('x',512*1024-30)+"\n"+ready),"event across window boundary");
        Assert(!Seen("Chat: "+ready+"\n"+noise),"no prefixed chat event");
        Assert(!Seen(noise+ready.Replace("18.42","18.38")),"no old server in tail");
        Assert(!Seen("")&&!Seen(noise),"empty or unrelated log");
        Assert(HostStatus.PhaseFor(test,test,null,true,false,now)==HostPhase.Starting,"port before map");
        Assert(HostStatus.PhaseFor(test,test,null,false,true,now)==HostPhase.Starting,"map without port");
        Assert(HostStatus.PhaseFor(test,test,null,true,true,now)==HostPhase.Ready,"confirmed loaded");
        Assert(HostStatus.PhaseFor(test,test,test,true,false,now)==HostPhase.Ready,"ready across log rotation");
        Assert(HostStatus.PhaseFor(other,test,test,true,false,now)==HostPhase.Starting,"reused PID is a different server");
        Assert(HostStatus.PhaseFor(null,test,null,false,false,now)==HostPhase.StoppedEarly,"interrupted start");
        Assert(HostStatus.PhaseFor(null,test,test,false,false,now)==HostPhase.Idle,"finished");
        using(var udp=new UdpClient(new IPEndPoint(IPAddress.Loopback,0))){
            int port=((IPEndPoint)udp.Client.LocalEndPoint!).Port;
            Assert(HostStatus.HasPort(Environment.ProcessId,port),"our UDP binding");
            Assert(!HostStatus.HasPort(-1,port),"foreign UDP binding");
        }
        L.Strict=true;
        var app=ArkLite.Program.CreateApp();
        var win=new Launcher(true);
        void Draw(int i){
            win.Example(i);
            win.Page.Measure(new Size(Ui.W,win.Page.Height));win.Page.Arrange(new Rect(0,0,Ui.W,win.Page.Height));win.Page.UpdateLayout();
        }
        Button Find(string key)=>Children<Button>(win.Page).Single(b=>b.IsEnabled&&(string)b.Tag==L.S(key));
        bool HasText(string value)=>Children<TextBlock>(win.Page).Any(b=>b.Text==value);
        bool Visible(string key)=>HasText(L.S(key));
        void Hint(Button b,string name){
            Assert(b.ToolTip is string tip&&tip.Length>2&&tip!=name&&tip==AutomationProperties.GetHelpText(b),"meaningful help "+name);
            Assert(ToolTipService.GetInitialShowDelay(b)<=500&&ToolTipService.GetShowDuration(b)>5000,"hover timing "+name);
        }
        foreach(var lang in L.All){
            L.Select(lang.Id);
            foreach(var (key,hint) in HelpHints.Items){
                Assert(HelpHints.Find(L.S(key))==L.S(hint),"localized hint "+lang.Id+" "+key);
            }
            Draw(34);
            var server=Find("Мой сервер");var mods=Find("Моды Steam");
            Hint(server,"server");Hint(mods,"mods");Hint(Find("К другу"),"friend");
            Hint(Find("Компактный вид"),"compact");Hint(Find("Измерить папку"),"measure");
            Assert(!Visible("Открыть мир для друзей"),"no second line in cards");
            Draw(195);
            var host=Find("Локальный сервер");var asaMods=Find("Моды");
            Assert(Canvas.GetLeft(host)==Canvas.GetLeft(server)&&Canvas.GetLeft(mods)==Canvas.GetLeft(asaMods),"shared positions");
            Hint(host,"ASA");Hint(Find("Сохранения"),"saves");
            Hint(Find("Сжатие и восстановление"),"restore");Hint(Find("Диагностика"),"health");
            var bubble=new ToolTip{Content=host.ToolTip,Style=(Style)app.FindResource(typeof(ToolTip))};
            bubble.Measure(new Size(500,500));bubble.Arrange(new Rect(bubble.DesiredSize));bubble.UpdateLayout();
            Assert(bubble.ActualWidth<=380&&bubble.ActualHeight>=40&&Children<TextBlock>(bubble).Any(t=>t.Text==(string)host.ToolTip&&t.TextWrapping==TextWrapping.Wrap&&t.FontSize>=16),"rendered help "+lang.Id);
            if(lang.Id=="ru"){
                var position=host.TranslatePoint(new Point(8,-bubble.ActualHeight-8),win.Page);
                var overlay=new Border{Background=new System.Windows.Media.VisualBrush(bubble){Stretch=System.Windows.Media.Stretch.None}};
                win.Page.At(overlay,position.X,position.Y,Math.Ceiling(bubble.ActualWidth),Math.Ceiling(bubble.ActualHeight));
                Snap(win.Page,(int)Ui.W,(int)win.Page.Height,"hover-server.png");
                win.Page.Children.Remove(overlay);
            }
            for(int group=0;group<WorldRates.Groups.Length;group++){
                Draw(group==0?27:43+group);
                var sliders=Children<Slider>(win.Page).Where(s=>s.Style==app.FindResource("RateSlider")).ToArray();
                Assert(sliders.Length==6,"six sliders on rate page "+group);
                foreach(var item in WorldRates.Items.Skip(6*group).Take(6)){
                    var tip=RateHelp.For(item);
                    Assert(tip.Length>=8&&!tip.Contains(item.Key)&&tip!=L.S("Передвинь ползунок или введи число в поле справа."),"plain rate help "+item.Key);
                    Assert(sliders.Any(s=>(string?)s.ToolTip==tip&&AutomationProperties.GetHelpText(s)==tip)
                        &&Children<TextBox>(win.Page).Any(box=>(string?)box.ToolTip==tip),"slider and input tips "+item.Key);
                }
            }
            Draw(145);
            Hint(Find("Запустить сервер"),"launch");
            Hint(Find("Рейты и разведение"),"rates");
            foreach(var edit in Children<TextBox>(win.Page).Where(e=>e.IsEnabled))
                Assert(edit.ToolTip!=null&&edit.FontSize>=16,"field guidance");
            Draw(147);
            var locked=Children<Button>(win.Page).Single(b=>(string)b.Tag==L.S("Запустить сервер"));
            Assert(!locked.IsEnabled&&ToolTipService.GetShowOnDisabled(locked)&&locked.ToolTip is string why&&why==L.S("Сначала закончи обновление сервера в Steam."),"blocked server help");
            Draw(220);Assert(Visible("Загрузка мира…")&&!Visible("Можно подключаться"),"honest progress");
            Draw(221);Assert(Visible("Сервер остановился при запуске"),"early exit screen");
            Draw(150);Assert(Visible("Можно подключаться"),"ready screen");
            Draw(151);
            var stop=Children<Button>(win.Page).Single(b=>(string)b.Tag==L.S("Остановить сервер"));
            var check=Find("Я сохранил мир");
            Assert(!stop.IsEnabled,"no unconfirmed close");
            check.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Assert(stop.IsEnabled,"confirm saved");
            check.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Assert(!stop.IsEnabled,"undo confirmation");
            Draw(148);
            var toggle=Find("Сохранять при остановке");
            Hint(toggle,"save on stop");
            Assert(AutomationProperties.GetItemStatus(toggle)==L.S("Выкл."),"save on stop is opt-in");
            var join=Children<PasswordBox>(win.Page).Single();
            join.Password="join-test";
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(AutomationProperties.GetItemStatus(toggle)==L.S("Вкл.")&&join.Password=="join-test","retain typed join password");
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));join.Clear();
            Assert(AutomationProperties.GetItemStatus(toggle)==L.S("Выкл."),"may disable before launch");
            Draw(222);Assert(AutomationProperties.GetItemStatus(Find("Сохранять при остановке"))==L.S("Вкл."),"remembered preference");
            Draw(223);
            Assert(Find("Сохранить и остановить").IsEnabled&&!Children<PasswordBox>(win.Page).Any(),"no password prompt in automatic mode");
            Draw(225);Assert(Visible("Мир сохранён. Сервер остановлен."),"saved and stopped confirmation");
            Draw(218);
            var ask=Children<PasswordBox>(win.Page).Single();
            var save=Children<Button>(win.Page).Single(b=>(string)b.Tag==L.S("Сохранить и остановить"));
            Assert(!save.IsEnabled,"blank admin password");
            ask.Password="test-only";Assert(save.IsEnabled,"RCON available");ask.Clear();
            Assert(!save.IsEnabled,"RCON disabled after clearing password");
            Draw(219);Assert(!HasText("open 26.12.34.56:7777")&&HasText("open 127.0.0.1:7777"),"no invented remote address");
        }
        app.Shutdown();
        Console.WriteLine($"PASS {checks} real UDP binding, server state, shutdown guard and translated tooltip checks");
    }
}
