using ArkLite;
using ArkLite.Delta;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Text.Json;

internal static partial class Program
{
    static void Studio28(string root)
    {
        var temp=Fixture(root);
        try{
            var path=Path.Combine(temp,"state.json");
            var style=new LauncherStyle();
            Assert(!style.ToTray&&!style.Compact&&style.Limit==0&&style.Cpu==0,"no implicit run or throttle");
            Assert(!style.Island(false,false)&&style.Island(true,false),"different defaults");
            var direct=style.Picture(false,true).Picture(true,false);
            Assert(direct.Island(false,false)&&!direct.Island(true,true),"game backgrounds independent");
            var setting=direct with{Ascended=true,Compact=true,ToTray=true,Limit=50,Cpu=25};
            LocalStore.Save(path,setting);
            Assert(LocalStore.Read<LauncherStyle>(path).Checked()==setting,"2.8 style survives restart");
            Assert((style with{Cpu=150,Limit=-30}).Checked()==style,"invalid limits fall back");
            var items=new GameTimeline([]);
            for(int i=0;i<100;i++)items=items.Append(new(i%2==0,GameEvent.Updated,DateTime.UtcNow.AddSeconds(i-100).Ticks,(uint)i));
            Assert(items.Items.Length==GameTimeline.Maximum&&items.Items[0].Build==99&&items.For(true).Items.Length==40,"bounded per edition");
            LocalStore.Save(path,items);
            Assert(GameTimeline.Read(path).Items.SequenceEqual(items.Items),"local timeline durable");
            File.WriteAllText(path,"{\"Items\":[null]}");
            Rejected(()=>GameTimeline.Read(path),"damaged activity file isolated");
            var log=new DiskLog([new(DateTime.UtcNow,400,1000,[400,0,0,0],[],101)]);
            var merged=Launcher.MergeMeasurements(items.Items,log);
            Assert(merged[0].Build==101&&merged[0].Saved==600&&merged[0].Size==400,"old disk samples imported");
            Assert(Launcher.MergeMeasurements(merged,log).Count(x=>x.Kind==GameEvent.Measured)==1,"no repeated readings");
            var span=new PresenceWatch();
            ContactView p=new("192.0.2.11","Test",Mood.Here,0,null);
            Assert(span.Observe([p],true,0).Length==0&&span.Observe([p],true,21000).Length==0,"no startup storm");
            span.Observe([p with{Mood=Mood.Away}],true,30000);
            Assert(span.Observe([p],true,40000).Single()==p.Nick,"arrival alert");
            Assert(span.Observe([p with{Mood=Mood.Playing}],true,42000).Length==0,"no alert on status change");
            span.Observe([],true,43000);
            Assert(span.Observe([p],true,44000).Length==0,"deduplicate brief drop");
            span.Observe([],true,119000);
            Assert(span.Observe([p],true,190000).Length==1,"allow a later reconnection");
            span.Observe([],false,200000);
            Assert(span.Observe([p],true,300000).Length==0,"reconnect quiet");
            Assert(AsaReminder.Shorten("😀\n"+new string('x',111),20).Length<=20&&AsaReminder.Shorten("A\0B",30)=="A B","shell text bounds");
            var gate=new QuietUpdates();
            Assert(!gate.Ready("a",0)&&!gate.Ready("a",29999)&&!gate.Ready("b",30000)&&gate.Ready("b",60000),"two stable observations");
            Assert(!gate.Ready(null,60001)&&!gate.Ready("b",90500),"transfer interrupts timer");
            Assert(LoadBudget.Target(500,700,800,25,8)==900&&LoadBudget.Target(500,700,150,25,8)==700,"processor allowance");
            var rate=new LoadBudget(25,0);
            Assert(rate.Reserve(25_000_000,1000)<=1000&&rate.Reserve(2_000_000,1000)==1955,"meter shared by all workers");
            using(var limited=new Job(_=>{},25)){
                var timer=Stopwatch.StartNew();
                for(int i=0;i<26;i++)limited.Pace(1_000_000);
                var elapsed=timer.Elapsed.TotalSeconds;
                Assert(elapsed>=.91,"sustained cap");
                Console.WriteLine($"Logical 25 MB/s · 26 x 1 MB in {elapsed:F3}s including first block burst");
                limited.Pace(2_000_000_000);
                var wait=limited.PaceAsync(1_000_000).AsTask();
                Assert(!wait.IsCompleted&&limited.RateWait>60,"ongoing delay");
                limited.Pause(true);
                var pausedClock=limited.BudgetClock;
                Thread.Sleep(100);
                Assert(limited.BudgetClock==pausedClock,"no credit gained on pause");
                timer.Restart();
                limited.Cancel();
                try{wait.GetAwaiter().GetResult();throw new Exception("rate cancellation lost");}catch(OperationCanceledException){}
                Assert(limited.RateWait==0&&timer.Elapsed.TotalSeconds<2,"cancel long rate wait");
            }
            using(var stop=new Job(_=>{},0,25)){
                stop.Pause(true);
                var waiting=stop.PaceAsync(14000).AsTask();
                Assert(!waiting.IsCompleted,"suspended metering");
                stop.Pause(false);waiting.GetAwaiter().GetResult();
            }
            var formatted=JsonSerializer.SerializeToUtf8Bytes(new{appnews=new{appid=346110,newsitems=new[]{new{
                appid=346110,gid="101",date=1700000000,feedname="steam_community_announcements",title="Read",
                contents="[h2]Title[/h2][list][*]Feature 1[*]Feature 2[/list]\n\n <img src='x'/>"}}}});
            Assert(NewsFeed.Parse(formatted,346110).Single().Body=="Title\n\nFeature 1\n\nFeature 2","Steam paragraph breaks and list items");
            Rejected(()=>NewsFeed.Parse("null"u8.ToArray(),346110),"malformed Steam root");
            Rejected(()=>NewsFeed.Parse("{\"appnews\":null}"u8.ToArray(),346110),"malformed Steam feed");
            VerifyFeed28();
            var evolved=new Installed(new Library(temp),"public",25,4,1054,new(){{Catalog.Base,4}},"");
            var earlier=new Launcher.Settings(PackMode.Fast,true,"previous",temp,null);
            Assert(earlier.Waiting(evolved),"new Evolved revision");
            earlier.Claim(evolved).Save(path);
            var recovered=LocalStore.Read<Launcher.Settings>(path);
            Assert(!recovered.Waiting(evolved)&&recovered.Unfinished!=null,"interrupted Evolved update resumes manually");
            Assert(recovered.Waiting(evolved with{Build=26}),"next revision remains eligible");
            Assert(!(earlier with{Unfinished=recovered.Unfinished}).Waiting(evolved),"manual work is never restarted by timer");
            Assert(!(earlier with{Root=temp+".other"}).Waiting(evolved),"respect Evolved library choice");
            VerifyFollow28(temp);
            VerifyLimitedPatch28(temp);
        }finally{EndFixture(root,temp);}
        Console.WriteLine($"PASS {checks} 2.8 checks");
    }

    static void VerifyFeed28()
    {
        var row=new{gid="320",appid=346110,feedname="steam_community_announcements",date=1784500000,
            title="[b]Title[/b] &amp; news",contents="[url=bad]Preview[/url] <img> {STEAM_CLAN_IMAGE}/foo/bar.jpg https://example.org/a \u202E",url="file:///not-used"};
        var data=JsonSerializer.SerializeToUtf8Bytes(new{appnews=new{appid=346110,newsitems=new[]{row,row,
            row with{gid="44",appid=2399830},row with{gid="55",feedname="other"},row with{gid="13/.."},
            row with{gid="29",date=1},row with{gid="30",date=1799999999}}}});
        var feed=NewsFeed.Parse(data,346110);
        Assert(feed.Length==3&&feed.First().Id==30&&feed.Last().Id==29,"filter, sort and deduplicate news");
        Assert(feed.All(x=>x.Title=="Title & news"&&x.Body=="Preview"&&x.Address.EndsWith("/"+x.Id)&&
            x.Address.StartsWith("https://store.steampowered.com/news/")),"only controlled announcement URLs");
        Rejected(()=>NewsFeed.Parse(data,2399830),"feed from wrong game");
        Rejected(()=>NewsFeed.Parse(new byte[600_000],346110),"oversized news payload");
        var files=new AsaHealth(AsaPlayStep.RecoverPatch,new(0,0,[]),null,false,false,false);
        Assert(files.Recover&&files.Hint().Item2.Contains("восстановление"),"recover before launch warnings");
        var launch=files with{Step=AsaPlayStep.Play,Files=true,Resources=new(8L<<30,30L<<30,[]),
            Crash=new(CrashKind.Display,DateTime.UtcNow.AddMinutes(-3))};
        Assert(launch.Hint().Item1.Contains("видеодрайвера"),"fresh display crash");
        Assert((launch with{Crash=new(CrashKind.Display,DateTime.UtcNow.AddDays(-8))}).Hint().Item1!="Возможен сбой видеодрайвера","no stale alarm");
    }
}
