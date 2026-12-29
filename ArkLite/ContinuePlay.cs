using System.Windows;
using System.Windows.Controls;
using static ArkLite.Ui;
namespace ArkLite;

// A local entry is a lookup key for an existing checked server profile.
// A remote entry is only an endpoint. Never replay commands, credentials or BAT files.
internal sealed record PlayTarget(string? Root,string? Map,string? Save,string? Host,int Port,int Query,string? Name)
{
    internal static PlayTarget Local(string root,string map,string save)=>new(root,map,save,null,0,0,null);
    internal static PlayTarget Remote(string host,int port,int query,string name)
    {
        string label;
        try{label=Verified.Label(name);}catch(InvalidDataException){label="";}
        return new(null,null,null,Verified.Host(host),port,query,label);
    }
    internal bool Valid{
        get{
            try{
                if(Root!=null)return Host==null&&Name==null&&Port==0&&Query==0&&Path.IsPathFullyQualified(Root)&&
                    !Root.StartsWith(@"\\")&&Worlds.Find(Map)?.Code==Map&&Map!=null&&Save!=null&&Verified.Folder(Save)==Save;
                return Map==null&&Save==null&&Verified.Host(Host)==Host&&Verified.Port(Port.ToString(),true)==Port&&
                    Verified.Port(Query.ToString())==Query&&(Name==""||Verified.Label(Name)==Name);
            }catch(Exception e)when(e is InvalidDataException or ArgumentException or IOException){return false;}
        }
    }
    internal ServerPlan? Find(string? current,IEnumerable<ServerPlan> plans)=>Valid&&Root!=null&&
        string.Equals(current,Root,StringComparison.OrdinalIgnoreCase)?plans.FirstOrDefault(p=>p.Info.Map==Map&&
        string.Equals(p.Save,Save,StringComparison.OrdinalIgnoreCase)):null;
}

// Local single-player and non-dedicated worlds use per-map directories.
// Use only the named live .ark, never a dated backup or a dedicated save.
internal sealed record LocalMap(World World,string Folder,DateTime Utc)
{
    internal static LocalMap? Find(Installed game){
        LocalMap? latest=null;
        foreach(var world in Worlds.All){
            if(!game.Depots.ContainsKey(world.Depot)||game.Branch is not {} branch||!Catalog.ById(world.Depot).Supports(branch))continue;
            var folder=Worlds.Slots(world.Code)[1];
            var path=Path.Combine(GameSettings.Saved(game.Lib.Game),folder,world.Code+".ark");
            try{
                PathRules.CheckNoLinks(path);
                var save=new FileInfo(path);
                if(save.Exists&&save.Length>0&&save.LastWriteTimeUtc<=DateTime.UtcNow&&
                    (latest==null||save.LastWriteTimeUtc>latest.Utc))latest=new(world,folder,save.LastWriteTimeUtc);
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException){}
        }
        return latest;
    }
}

internal sealed partial class Launcher
{
    LocalMap? lastMap;
    void LocalMapDetails(LocalMap map)
    {
        if(Busy())return;
        if(!preview){
            Refresh();
            if(installed is not {Complete:true} game||LocalMap.Find(game)!=map){
                lastMap=null;probedGame=null;Draw();ProbeCrashes();return;
            }
        }
        var c=Dialog(L.S("Локальный мир"),696,424);
        c.Scene(Worlds.Index(map.World.Depot),30,85,164,104);
        c.T(map.World.Label,219,93,430,24,Text,700);
        c.T(L.S("Сохранено · ")+map.Utc.ToLocalTime().ToString("g",L.Culture),220,142,430,16,Mint,550);
        c.Para(L.S("Steam откроет ARK. В меню локальной игры выбери эту карту. Сохранение загрузит сама игра."),31,219,627,92,16,Text);
        c.Action(L.S("Копии мира"),30,338,234,52,()=>{backupClient=true;pickedWorld=map.Folder;Backups();},"save");
        c.Action(L.S("Играть через Steam"),346,338,319,52,()=>{Dismiss();LaunchGame();},"play",true);
    }
    void PlayButtons(Canvas photo,bool landing=false)
    {
        var last=settings.Recent;
        var plan=last?.Find(ServerRoot,worlds);
        bool solo=lastMap!=null&&lastMap.Utc.Ticks>settings.RecentUtc;
        if((!solo&&(last is not {Valid:true}||last.Root!=null&&plan==null))||details){
            photo.Action(L.S("Играть"),40,186,landing?220:167,landing?55:51,LaunchGame,"play",true,fs:18);
            photo.Action(L.S("Папка игры"),landing?273:219,186,landing?169:157,landing?55:51,OpenFolder,"folder",false,false,Text);
            return;
        }
        var map=lastMap;
        string label=solo?map!.World.Label+"   ·   "+L.S("Локальный мир"):
            plan==null?(last!.Name is {Length:>0}?last.Name:last.Host!):plan.Info.World.Label+"   ·   "+L.S("Мой сервер");
        string info=solo?label:plan==null?last!.Host+":"+last.Query:plan.Info.World.Label+"   ·   "+plan.Save;
        photo.Action(L.S("Продолжить"),40,185,204,51,()=>{if(solo)LocalMapDetails(map!);else ResumePlay(last!);},"play",true,fs:17).ToolTip=info;
        photo.Action(L.S("Играть"),254,185,122,51,LaunchGame,"game").ToolTip=L.S("Обычный запуск через Steam");
        var folder=photo.Hit(L.S("Папка игры"),386,185,51,51,OpenFolder,Wash,Line);folder.ToolTip=L.S("Папка игры");
        folder.Face().Icon("folder",15,15,21,Text);
        var recent=photo.Hit(L.S("Последний запуск"),40,238,399,31,()=>LastPlay(info));
        recent.ToolTip=info;
        recent.Face().T(label+"   ›",4,4,389,14,"#F0F5FA",600);
    }
    void LastPlay(string info)
    {
        var c=Dialog(L.S("Последний запуск"),628,326);
        c.T(info,31,85,568,18,Mint,600).ToolTip=info;
        c.Para(L.S("Можно убрать «Продолжить» с главной. Мир, настройки и избранные серверы сохранятся."),31,132,566,95,16,Text);
        c.Action(L.S("Убрать с главной"),30,245,277,51,()=>{settings=settings with{Recent=null,RecentUtc=DateTime.UtcNow.Ticks};Save2();Draw();},"close");
        c.Action(L.S("Готово"),364,245,234,51,Dismiss,"check",true);
    }
    void ResumePlay(PlayTarget entry)
    {
        if(Busy()||!entry.Valid||settings.Recent!=entry)return;
        if(!preview){
            Refresh();
            if(installed is not {Complete:true}||installed.Lib.IsTransferring){NeedGame();return;}
        }
        if(entry.Root==null){
            var profile=friends.FirstOrDefault(p=>p.Address==entry.Host&&p.GamePort==entry.Port&&p.QueryPort==entry.Query);
            if(profile!=null){
                var match=MatchReport.Compare(profile,installed,preview?previewMods:Workshop.Ready(installed!.Lib.Game),null,preview?true:null);
                if(!match.Ready){friend=profile;modsRead=false;Go(Deck.Friends,false,true);return;}
            }
            AskJoin(entry.Host!,entry.Port,entry.Query,entry.Name is {Length:>0}?entry.Name:entry.Host!,profile:profile);
            return;
        }
        if(entry.Find(ServerRoot,worlds) is not {} plan){Go(Deck.Host);return;}
        if(!preview&&LocalServer.Find(entry.Root)!=null){
            if(activeWorld!=null&&(activeWorld.Map!=plan.Info.Map||activeWorld.QueryPort!=plan.Info.QueryPort)){
                Go(Deck.Host);return;
            }
            EnterLocal(plan);return;
        }
        if(!preview&&!File.Exists(GameSettings.Exe(entry.Root))){Go(Deck.Host);return;}
        // The standard flow rechecks version, mods, passwords and the approval
        // stamp. Changing the map/profile cannot bypass the launch confirmation.
        hostPlan=plan.Checked();configuredRoot=entry.Root;scriptHint=null;
        QuickStart();
    }
}
