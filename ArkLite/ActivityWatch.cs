namespace ArkLite;

// Only an offline -> online transition for an accepted contact can raise a notice.
// Suppress the initial exchange, reconnect storms and sub-minute flapping.
internal sealed class PresenceWatch
{
    readonly HashSet<string> online=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,long> sent=new(StringComparer.OrdinalIgnoreCase);
    long? since;
    internal string[] Observe(IEnumerable<ContactView> people,bool connected,long now)
    {
        if(!connected){since=null;online.Clear();sent.Clear();return [];}
        since??=now;
        HashSet<string> current=new(StringComparer.OrdinalIgnoreCase);
        List<string> arrivals=[];
        foreach(var p in people){
            if(p.Mood==Mood.Away||!current.Add(p.Host)||online.Contains(p.Host)||now-since.Value<15_000)continue;
            if(sent.TryGetValue(p.Host,out long last)&&now-last<120_000)continue;
            sent[p.Host]=now;
            arrivals.Add(p.Nick);
        }
        online.Clear();online.UnionWith(current);
        if(sent.Count>512)foreach(var old in sent.Where(p=>now-p.Value>=120_000).ToList())sent.Remove(old.Key);
        return [..arrivals];
    }
}
internal sealed record EditionStamp(string Disk,string Content,uint Build)
{
    internal static string Key(string raw)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
    internal static EditionStamp Of(Installed game)=>new(Key(game.Lib.Root.ToUpperInvariant()),Key(game.Mark),game.Build);
    internal static EditionStamp Of(AsaInstall game)=>new(Key(game.Lib.Root.ToUpperInvariant()),Key(game.Build+"/"+
        string.Join(';',game.Depots.OrderBy(x=>x.Id).Select(x=>$"{x.Id}:{x.Manifest}"))),game.Build);
    internal bool Valid=>Disk is {Length:64}&&Content is {Length:64}&&Build!=0;
}
internal sealed record ObservedGames(EditionStamp? Evolved=null,EditionStamp? Ascended=null)
{
    internal ObservedGames Change(bool asa,EditionStamp next,out bool update)
    {
        var old=asa?Ascended:Evolved;
        update=old is {Valid:true}&&old.Disk==next.Disk&&old!=next;
        return asa?this with{Ascended=next}:this with{Evolved=next};
    }
}

internal sealed partial class Launcher
{
    readonly PresenceWatch arrivals=new();
    string? releaseNotice;
    uint lastEvolvedAlert,lastAsaAlert;
    ObservedGames seen=new();
    bool canObserve;
    static string SeenFile=>Path.Combine(LocalStore.Folder,"seen-v28.json");
    void WatchContacts()
    {
        if(preview)return;
        var names=arrivals.Observe(People(),contacts.Connected&&contacts.Book.Enabled&&style.NotifyFriends,Environment.TickCount64);
        if(names.Length!=0)Announce(L.S("Друзья"),names.Length==1?L.F($"{names[0]} теперь в сети"):L.F($"Друзья в сети · {names.Length}"));
    }
    void StartObserving()
    {
        if(preview)return;
        try{
            if(File.Exists(SeenFile))seen=LocalStore.Read<ObservedGames>(SeenFile,4096);
            canObserve=true;
        }catch(Exception e)when(LocalError(e)){canObserve=false;}
        ObserveGames();
    }
    void ObserveGames(bool ours=false)
    {
        if(preview||!canObserve)return;
        void Apply(bool asa,EditionStamp stamp){
            var next=seen.Change(asa,stamp,out bool update);
            if(next==seen)return;
            LocalStore.Save(SeenFile,next);
            seen=next;
            if(update){
                AddEvent(asa,asa&&ours?GameEvent.LauncherPatch:GameEvent.Updated,stamp.Build);
                if(style.NotifyGames&&!(ours&&asa))Announce(asa?"ARK Ascended":"ARK Evolved",L.S("Игра обновлена")+"   ·   "+stamp.Build);
            }
        }
        try{
            if(installed is {Complete:true} game&&!game.Lib.IsTransferring){
                lastEvolvedAlert=0;Apply(false,EditionStamp.Of(game));
            }else if(installed is {Flags:6} pending&&lastEvolvedAlert!=pending.Build&&style.NotifyGames){
                lastEvolvedAlert=pending.Build;Announce("ARK Evolved",L.S("Доступно обновление"));
            }
            if(deskGame is {Ready:true} asa&&!asa.Lib.IsTransferring&&!Delta.PatchLedger.Pending(asa.Lib)){
                lastAsaAlert=0;Apply(true,EditionStamp.Of(asa));
            }else if(deskGame is {CanPlan:true,Ready:false} patch&&lastAsaAlert!=patch.Build&&style.NotifyGames&&!AsaFor(patch)){
                lastAsaAlert=patch.Build;Announce("ARK Ascended",L.S("Доступно обновление"));
            }
        }catch(Exception e)when(LocalError(e)){/* An optional local journal cannot block a game or an update. */}
    }
    void RegisteredPatch()
    {
        if(preview)return;
        InvalidateDesk();RefreshDesk();ObserveGames(true);Draw();
    }
}
