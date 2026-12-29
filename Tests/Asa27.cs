using ArkLite;
using ArkLite.Delta;
using System.IO;
using System.Text.Json;
using System.Security.Cryptography;
using SteamKit2;

internal static partial class Program
{
    static void Products27()
    {
        static KeyValue App(params (uint Id,uint Dlc,ulong Gid)[] rows)
        {
            var root=new KeyValue("appinfo");
            var depots=new KeyValue("depots");root.Children.Add(depots);
            var branches=new KeyValue("branches");depots.Children.Add(branches);
            var branch=new KeyValue("public");branches.Children.Add(branch);
            branch.Children.Add(new("buildid","870"));
            foreach(var row in rows){
                var depot=new KeyValue(row.Id.ToString());depots.Children.Add(depot);
                depot.Children.Add(new("dlcappid",row.Dlc.ToString()));
                var manifests=new KeyValue("manifests");depot.Children.Add(manifests);
                var files=new KeyValue("public");manifests.Children.Add(files);
                files.Children.Add(new("gid",row.Gid.ToString()));
                files.Children.Add(new("size","21100001"));files.Children.Add(new("download","1234"));
            }
            return root;
        }
        const uint map=2827030;
        var root=App((AsaInstall.Base,0,91),(map,map,44));
        var selection=AsaCatalog.Pick([AsaInstall.Base,map]);
        var products=new Dictionary<uint,KeyValue>{{AsaInstall.Id,root}};
        Rejected(()=>SteamSession.JoinedRelease(selection,products),"missing DLC even with stale game metadata");
        products.Add(map,App((map,map+10,81)));
        Rejected(()=>SteamSession.JoinedRelease(selection,products),"mismatched DLC product");
        products[map]=App((map,map,0));
        Rejected(()=>SteamSession.JoinedRelease(selection,products),"missing public manifest id");
        products[map]=App((map,map,81));
        var release=SteamSession.JoinedRelease(selection,products);
        Assert(release.Build==870&&release.App==AsaInstall.Id&&release.Depots.Select(d=>d.Gid).SequenceEqual(new ulong[]{91,81}),"separate map product used");
        Assert(root["depots"][map.ToString()]["manifests"]["public"]["gid"].Value=="44","Steam results unchanged");
        products.Remove(AsaInstall.Id);
        Rejected(()=>SteamSession.JoinedRelease(selection,products),"missing base game");
        var classic=new Selection(Branch.Public,PackMode.Fast,[Catalog.Base]);
        products[Catalog.App]=App((Catalog.Base,0,96));
        Assert(SteamSession.JoinedRelease(classic,products).Depots.Single().Gid==96,"Evolved uses the game product");
    }
    static void Asa27(string root)
    {
        Products27();
        using var x=new Case27(root);
        using var job=new Job(_=>{});
        var game=AsaInstall.Read(x.Lib.For(Catalog.App))!;
        Assert(game.Lib.IsAsa&&game.Root==x.Lib.Game&&game.Lib.Acf==x.Lib.Acf,"ASA-specific identity even from generic Steam discovery");
        using(var patch=x.Begin()){
            Assert(game.PlanLaunch() is {Step:AsaPlayStep.RecoverPatch,SteamUri:null},"play cannot bypass a pending patch");
            new PatchTransaction(patch,job,()=>{}).Undo();
        }
        string[] files=[@"SavedArksLocal\TheIsland_WP\Player.arkprofile",@"SavedArksLocal\TheIsland_WP\TheIsland_WP.arkbak",
            @"SavedArksLocal\TheCenter_WP\TheCenter_WP.ark",@"SavedArksLocal\Local.arkcharactersetting",
            @"LocalProfiles\Local.arkprofile",@"SaveGames\Player.sav",@"DinoExports\Creature.ini"];
        string Write(string home,string relative,string content){
            var path=PathRules.FileUnder(home,relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path,content);return path;
        }
        string saved=GameSettings.Saved(game.Root);
        foreach(var path in files)Write(saved,path,"save "+path);
        var secret=Write(saved,@"Config\Windows\GameUserSettings.ini","placeholder");
        var live=AsaWorlds.Inspect(x.Lib,false,default);
        Assert(live.Live.Length==4&&live.Live.Sum(e=>e.Count)==8&&live.Copies.Length==0,"all nested and shared saves");
        foreach(var item in live.Live){
            var created=AsaWorlds.Create(item.Area,job);
            AsaWorlds.Verify(created,job);
            Assert(created.Count==item.Count&&created.Size==item.Bytes,"inventory and backup "+item.Area.Folder);
        }
        var area=live.Live.First().Area;
        var first=AsaWorlds.Inspect(x.Lib,false,default).Copies.Single(c=>c.Area==area);
        File.WriteAllText(x.FileName(Case27.Guard),"new world");
        var extra=Write(saved,@"SavedArksLocal\TheCenter_WP\Additional.arktribe","other tribe");
        Rejected(()=>AsaWorlds.Restore(first,job,()=>throw new IOException("simulated move error")),"failure restoring");
        Assert(File.ReadAllText(x.FileName(Case27.Guard))=="new world"&&File.Exists(extra),"old folder put back");
        var backup=AsaWorlds.Restore(first,job)??throw new Exception("expected previous folder");
        Assert(File.ReadAllText(x.FileName(Case27.Guard))=="keep"&&!File.Exists(extra)&&File.ReadAllText(secret)=="placeholder","whole restore, no mixing");
        AsaWorlds.Verify(backup,job);
        AsaWorlds.Restore(backup,job);
        Assert(File.ReadAllText(x.FileName(Case27.Guard))=="new world"&&File.Exists(extra),"back up the previous version");
        Assert(!Directory.EnumerateFiles(area.Store,"GameUserSettings.ini",SearchOption.AllDirectories).Any(),"no private settings in backups");
        var altered=Path.Combine(first.Content,@"TheIsland_WP\world.ark");
        File.WriteAllText(altered,"BAD!");
        Rejected(()=>AsaWorlds.Verify(first,job),"corrupt archive");
        Rejected(()=>AsaWorlds.Restore(first,job),"corrupt archive can't overwrite worlds");
        Assert(File.ReadAllText(x.FileName(Case27.Guard))=="new world","prevalidated restoration");
        Rejected(()=>AsaWorlds.Restore(backup with{Area=area with{Folder="Config"}},job),"cannot restore to Config");
        Rejected(()=>AsaWorlds.Create(area with{Folder=@"..\Engine"},job),"reject traversal");
        Rejected(()=>AsaWorlds.Create(area with{Lib=area.Lib.For(Catalog.App)},job),"never copy Evolved from ASA");
        string conflict=Write(saved,@"SavedArksLocal\TheIsland_WP\test.exe","not game content");
        Rejected(()=>AsaWorlds.Create(area,job),"disallow executable in worlds");
        File.Move(conflict,Path.Combine(x.Lib.Root,"unknown"));
        var cfg=Path.Combine(first.DirectoryName,"world.json");
        var metadata=LocalStore.Read<AsaWorldMeta>(cfg);
        metadata.Files[0]=metadata.Files[0] with{File=@"..\unsafe.ark"};
        LocalStore.Save(cfg,metadata);
        Rejected(()=>AsaWorlds.Restore(first,job),"metadata cannot escape");
        Assert(AsaWorlds.Inspect(x.Lib,false,default).Invalid==1,"unreadable backup is displayed");
        using(var cancel=new Job(_=>{})){
            cancel.Cancel();
            try{AsaWorlds.Create(area,cancel);throw new Exception("ignored cancel");}catch(OperationCanceledException){}
        }
        var mods=AsaModList.Folder(game);
        void Plugin(uint id,int version,string name,string description){
            Write(mods,$@"{id}_{version}\Plugin\Plugin.uplugin",JsonSerializer.Serialize(new{FriendlyName=name,Description=description}));
            Write(mods,$@"{id}_{version}\Plugin\Content\Paks\Plugin.pak","data");
        }
        Plugin(17,8,"Old version","");Plugin(17,9,"Island Structures","&cf_ugcID=17");
        Plugin(83,10,"Outfit","CUSTOM COSMETIC&cf_ugcID=83");Plugin(127,23,"Mismatch","&cf_ugcID=49");
        Write(mods,@"a_52\bad",".");Write(mods,@"66_99\broken.uplugin","{");
        var items=AsaModList.Read(game,default);
        Assert(items is {Items.Length:2,Skipped:3,OldCopies:1}&&items.Items.Any(m=>m.Project==17&&m.Version==9),"CF duplicates and untrusted metadata");
        Assert(items.Items.Single(x=>x.Project==83).Cosmetic,"cosmetic distinction");
        for(uint id=200;id<218;id++)Plugin(id,1,"Sample "+id,"");
        Plugin(200,2,"Broken newer version","&cf_ugcID=666");
        var single=AsaModList.Read(game,default,true);var multiple=AsaModList.Read(game,default);
        Assert(single.Items.SequenceEqual(multiple.Items)&&single.OldCopies==multiple.OldCopies&&single.Skipped==multiple.Skipped&&
            single.Items.Single(x=>x.Project==200).Version==1,"same mod selection and order with parallel metadata");
        using(var canceled=new CancellationTokenSource()){
            canceled.Cancel();
            try{AsaModList.Read(game,canceled.Token);throw new Exception("mod scan did not cancel");}
            catch(OperationCanceledException){}
        }
        var draft=new AsaModDraft([17,83]);
        draft.Toggle(100);draft.Move(100,-1);
        Assert(draft.List=="17,100,83"&&draft.Filter(items,true,"100",false).Single().Version==0,"load order and missing mods");
        draft.Replace("83,17 83\r\n140");
        Assert(draft.List=="83,17,140"&&draft.Filter(items,false,"ISLAND",false).Length==1,"ordered import and search");
        foreach(var invalid in new[]{"0","-12","1?server","124 & run","1 /x","2147483648","https://example.com","10\0"})
            Rejected(()=>draft.Replace(invalid),"untrusted input "+invalid);
        Assert(draft.List=="83,17,140","invalid list doesn't change selection");
        Assert(items.Missing(draft.Order)==1,"count missing projects even when filtered");
        Rejected(()=>draft.Replace("-mods=17,83",items),"known client-only cosmetic in pasted option");
        Assert(draft.List=="83,17,140","invalid import left prior set unchanged");
        draft.Replace("  -MODS=\"17,140,17,212\"  ",items);
        Assert(draft.List=="17,140,212"&&items.Missing(draft.Order)==2,"copied option, stable order and missing mods");
        foreach(var input in new[]{"-mods=", "-mods=\"\"", "-mods=,,", "-mods=17 -Port=1", "start Server.exe -mods=17", "-mods=17 & echo 1"})
            Rejected(()=>draft.Replace(input,items),"reject malformed/multiple options");
        Assert(draft.List=="17,140,212","refuse to clear on invalid pasted option");
        draft.Replace("   ",items);Assert(draft.Order.Count==0,"empty input explicitly clears the set");
        var serverRoot=Path.Combine(x.Lib.Apps,"common",AsaServer.Folder);
        string app=Path.Combine(x.Lib.Apps,"appmanifest_2430930.acf");
        void State(int flags)=>File.WriteAllText(app,"\"AppState\" { \"appid\" \"2430930\" \"installdir\" \""+AsaServer.Folder+"\" \"StateFlags\" \""+flags+"\" \"buildid\" \"201\" }");
        Assert(AsaServer.Read(x.Lib)==null,"no server inferred from game");
        Write(serverRoot,AsaServer.Binary,"non-executable fixture");
        State(518);
        var paused=AsaServer.Read(x.Lib)!;
        Assert(!paused.Ready,"pending update blocks server");
        Rejected(()=>paused.Preflight(game,AsaProfile.Initial),"pending launch");
        State(4);
        var host=AsaServer.Read(x.Lib.For(Catalog.App))!;
        Assert(host.Ready&&host.Lib.IsAsa&&host.Root==serverRoot&&host.Executable!=GameSettings.Exe(serverRoot),"dedicated ASA installation");
        var profile=AsaProfile.Initial with{Name="North beach",Port=37671,Slots=15,Map=2827030,Mods=[17,100]};
        var args=host.StartInfo(profile);
        Assert(!args.UseShellExecute&&args.ArgumentList.SequenceEqual(["TheCenter_WP?listen?SessionName=North beach","-Port=37671","-WinLiveMaxPlayers=15","-server","-log","-mods=17,100"]),"ASA arguments and port");
        foreach(var pack in AsaCatalog.Packs)Assert(AsaMap.Get(pack.Depot).Code.EndsWith("_WP")&&AsaMap.Get(pack.Depot).Title==pack.Title,"map "+pack.Title);
        Assert(!AsaProfile.Initial.Arguments().Any(a=>a.StartsWith("-mods=")),"no unsolicited mods");
        Rejected(()=>(profile with{Name="a?ServerPassword=unsafe"}).Arguments(),"argument injection");
        Rejected(()=>(profile with{Map=346111}).Arguments(),"ASE map");
        Rejected(()=>(profile with{Slots=-1}).Arguments(),"invalid player count");
        Rejected(()=>(profile with{Mods=[1,1]}).Arguments(),"duplicates");
        Rejected(()=>(profile with{Mods=[uint.MaxValue]}).Arguments(),"invalid mod");
        Rejected(()=>host.Preflight(game,profile with{Map=3349320}),"client missing DLC");
        Assert(!File.Exists(AsaProfileFile()),"no preference writes on inspection");
        string AsaProfileFile()=>Path.Combine(game.Lib.Work,"server-profile-v1.json");
        var ini=Write(serverRoot,@"ShooterGame\Saved\Config\WindowsServer\GameUserSettings.ini",
            "[ServerSettings]\r\nXPMultiplier=3.75\r\nSomethingElse=keep\r\n");
        host.Configure(profile,"");
        Assert(!Directory.EnumerateFiles(Path.GetDirectoryName(ini)!,"*.bak").Any(),"untouched rates mean untouched server settings");
        var rates=host.ReadRates();Assert(rates.Rates.Xp==3.75m,"read server rates");
        var tweaks=new RateDraft(rates);
        tweaks.Preset(1);tweaks.Set(6,.3m);tweaks.Set(17,2.23m);tweaks.SinglePlayer=false;
        profile=profile with{Rates=AsaRates.From(tweaks.Build())};
        Rejected(()=>host.Configure(profile,"bad\nkey"),"INI injection");
        host.Configure(profile,"LocalJoin0");
        var updated=host.ReadRates();
        Assert(updated.Rates.Xp==2&&updated.Rates.Hatch==5&&updated.SinglePlayer==false&&updated.Tweaks?["BabyCuddleIntervalMultiplier"]==.3m,"server rates apply to both INI files");
        Assert(GameSettings.JoinConfigured(host.Root)&&File.ReadAllText(ini).Contains("SomethingElse=keep")&&
            Directory.EnumerateFiles(Path.GetDirectoryName(ini)!,"*.bak").Count()==1,"existing config preserved and backed up");
        profile.Save(game);var reload=AsaProfile.Load(game);
        Assert(reload.Arguments().SequenceEqual(profile.Arguments())&&reload.Rates?.Values.Xp==2,"saved profile");
        Assert(!File.ReadAllText(AsaProfileFile()).Contains("LocalJoin0")&&!string.Join(' ',profile.Arguments()).Contains("LocalJoin0"),"no join password in args or profile");
        Write(serverRoot,@"ShooterGame\Saved\SavedArks\TheIsland_WP\TheIsland_WP.ark","world");
        Write(serverRoot,@"ShooterGame\Saved\SavedArks\TheIsland_WP\old.arkrbf","rollback");
        var serverShelf=AsaWorlds.Inspect(host.Lib,true,default);
        Assert(serverShelf.Live.Single().Count==2&&serverShelf.Copies.Length==0,"separate server saves");
        AsaWorlds.Verify(AsaWorlds.Create(serverShelf.Live.Single().Area,job),job);
        Assert(AsaWorlds.Inspect(host.Lib,true,default).Copies.Single().Area.Store!=area.Store,"separate server backups");
        var firstServer=AsaWorlds.BeforeLaunch(host.Lib,job)!;
        Assert(firstServer==AsaWorlds.BeforeLaunch(host.Lib,job)&&AsaWorlds.Inspect(host.Lib,true,default).Copies.Length==1,
            "automatic backups reuse identical verified worlds");
        var sv=Path.Combine(serverRoot,@"ShooterGame\Saved\SavedArks\TheIsland_WP\TheIsland_WP.ark");
        var when=File.GetLastWriteTimeUtc(sv);
        File.WriteAllText(sv,"other");File.SetLastWriteTimeUtc(sv,when);
        var secondServer=AsaWorlds.BeforeLaunch(host.Lib,job)!;
        Assert(secondServer.Id!=firstServer.Id,"changed world with identical size and timestamp gets a new copy");
        File.WriteAllText(Path.Combine(secondServer.Content,@"TheIsland_WP\TheIsland_WP.ark"),"wrong");
        Assert(AsaWorlds.BeforeLaunch(host.Lib,job)!.Id!=secondServer.Id,"damaged backup is never reused");
        using(var cancel=new Job(_=>{})){
            bool stopped=false;
            using var partial=new Job(_=>{stopped=true;cancel.Cancel();});
            using var cancelRequest=cancel.Token.Register(partial.Cancel);
            try{AsaWorlds.Create(area,partial);throw new Exception("cancel ignored");}catch(OperationCanceledException){}
            Assert(stopped&&!Directory.EnumerateDirectories(area.Store,"copy-*").Any(),"partial copy cleaned");
        }
        Console.WriteLine("PASS "+checks+" Ascended world, mods, server, and profile checks");
    }
}
