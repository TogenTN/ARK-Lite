using System.Text.RegularExpressions;
using static ArkLite.Ui;
namespace ArkLite;

// Only a user-selected set is shared. A larger set travels in a normal invitation,
// never as a truncated list which could be mistaken for a complete installation.
internal sealed record LobbyStatus(bool Ready,string Map,string Branch,string Version,uint Build,string Mods,int Count)
{
    internal const int Limit=20;
    internal bool Complete=>Count<=Limit;
    internal bool Allowed{
        get{
            if(Map==null||Worlds.Find(Map)==null||Branch is not ("public" or "preaquatica")||
                Version==null||!Regex.IsMatch(Version,@"\A(?:[0-9]{1,8}(?:\.[0-9]{1,8})?)?\z")||
                Mods==null||Mods.Length>399||Count is <0 or >200)return false;
            if(!Complete||Count==0)return Mods.Length==0;
            if(Mods.Length==0||!Regex.IsMatch(Mods,@"\A[1-9][0-9]{0,18}(?:,[1-9][0-9]{0,18}){0,19}\z"))return false;
            return Mods.Split(',').Distinct().Count()==Count&&Mods.Count(x=>x==',')==Count-1;
        }
    }
    internal static LobbyStatus Share(Together selected,Installed game,bool ready)=>
        new(ready,selected.Map,game.BranchId,game.Version,game.Build,
            selected.Mods.Length>Limit?"":string.Join(",",selected.Mods),selected.Mods.Length);
    internal Together AsProfile()=>Complete&&Allowed?
        Together.Create() with{Map=Map,Branch=Branch,Version=Version,Build=Build,Mods=Verified.Mods(Mods)}:
        throw new InvalidDataException(L.S("Попроси полное приглашение с модами."));
}

internal sealed partial class Launcher
{
    Together? lobbyShare;
    bool declaredReady;
    LobbyStatus? LiveLobby()
    {
        if(lobbyShare==null||installed==null||!contacts.Book.Enabled)return null;
        try{
            var game=preview?installed:Installed.Read(installed.Lib);
            if(game==null||!preview&&!game.Complete)return null;
            var match=MatchReport.Compare(lobbyShare,game,ReadyMods(),complete:true);
            var notice=LobbyStatus.Share(lobbyShare,game,declaredReady&&match.Ready);
            return notice.Allowed?notice:null;
        }catch(Exception e)when(BadContacts(e)){return null;}
    }
    ulong[] ReadyMods()=>preview?previewMods:GameRoot==null?[]:Workshop.Ready(GameRoot);
    void PublishLobby(Together? target,bool ready)
    {
        lobbyShare=target;declaredReady=ready;
        contacts.Activity=contacts.Activity with{Lobby=LiveLobby()};
        nextLinkCheck=0;
    }
    void Lobby(Together? selected=null,int offset=0)
    {
        if(!contacts.Book.Enabled){SocialSettings();return;}
        if(hostPlan==null&&ServerRoot!=null)LoadHost();
        var minePlan=hostPlan?.Info??Together.Create();
        var chosen=selected??lobbyShare??friend??minePlan;
        var local=ReadyMods();
        var match=MatchReport.Compare(chosen,installed,local,complete:preview?true:null);
        var c=Dialog(L.S("Лобби друзей"),858,699,()=>OpenContacts());
        c.T(MyStatus+"     ·     "+contacts.Book.Nick,30,70,793,15,Sub);
        var card=c.Sheet(30,105,798,109);
        card.Scene(Worlds.Index(chosen.World.Depot),10,10,123,89,10);
        card.T(chosen.World.Label+"    ·    "+chosen.Branch+"   "+chosen.Version,151,11,429,17,Text,650);
        card.T(L.F($"Модов — {chosen.Mods.Length}")+"    ·    "+(match.Ready?L.S("Всё готово"):Mismatch(match)),151,39,429,14,match.Ready?Mint:Gold);
        card.Action(chosen==minePlan?L.S("Мой сервер"):L.S("Мой профиль"),145,64,205,39,()=>Lobby(minePlan),"maps",false,true,Sub,14).IsEnabled=lobbyShare==null;
        if(friend!=null)card.Action(L.S("Набор друга"),353,64,220,39,()=>Lobby(friend),"people",false,true,Sub,14).IsEnabled=lobbyShare==null;
        if(lobbyShare!=null){
            bool canConfirm=match.Ready&&!declaredReady;
            if(canConfirm)card.Action(L.S("Я готов"),594,9,190,43,()=>{PublishLobby(chosen,true);Lobby(chosen);},"check",true);
            card.Action(L.S("Выйти из лобби"),594,canConfirm?56:30,190,canConfirm?43:49,()=>{PublishLobby(null,false);Lobby(chosen);},"close");
        }
        else card.Action(match.Ready?L.S("Я готов"):L.S("Готовлюсь"),594,30,190,49,()=>{
            var data=installed!=null?LobbyStatus.Share(chosen,installed,match.Ready):null;
            if(data?.Allowed!=true||!match.Installed){NeedGame();return;}
            PublishLobby(chosen,match.Ready);Lobby(chosen);
        },"people",true).IsEnabled=contacts.Connected&&match.Installed;
        string privacy=lobbyShare==null?
            L.S("Вступая, ты делишься со своими друзьями готовностью, версией игры, картой и списком до 20 модов до выхода из лобби или закрытия приложения."):
            L.S("Друзья видят выбранный набор и твою готовность. Чтобы сменить набор или подтвердить готовность заново, выйди и вступи снова.");
        c.Para(privacy,32,228,796,65,14,Sub);
        var block=c.Panel(31,300,796,296);
        void Paint(){
            block.Children.Clear();
            var list=People().Where(x=>x.Mood!=Mood.Away).OrderByDescending(x=>x.Lobby!=null).ToArray();
            int step=Math.Clamp(offset,0,Math.Max(0,(list.Length-1)/3));
            block.T(L.F($"В лобби — {list.Count(p=>p.Lobby!=null)}"),1,7,468,17,Text,600);
            block.Pager(step,list.Length,3,623,0,page=>Lobby(chosen,page));
            if(list.Length==0)block.Para(L.S("В сети пока никого нет. Добавь друга по коду в одной сети Radmin VPN."),30,105,723,95,16,Sub);
            int i=0;
            foreach(var user in list.Skip(step*3).Take(3)){
                var status=user.Lobby;
                var row=block.Sheet(0,48+82*i++,795,74);
                Avatar(row,user,13,13,46);
                row.T(user.Nick,74,9,232,17,Text,650);
                row.T(status==null?ContactStatus(user):status.Ready?L.S("Готов"):L.S("Готовится"),75,37,228,14,status?.Ready==true?Mint:Sub);
                if(status==null){row.T(L.S("Вне лобби"),335,23,336,15,Muted);continue;}
                row.T(Worlds.Get(status.Map).Label+"   ·   "+status.Branch+"   "+status.Version,307,11,318,15,Text,550);
                string result;
                if(!status.Complete)result=L.S("Нужно приглашение");
                else{
                    var theirs=status.AsProfile();
                    var compare=MatchReport.Compare(theirs,installed,local,complete:preview?true:null);
                    result=!compare.Ready?Mismatch(compare):chosen.Map!=status.Map?L.S("Другая карта"):
                        !chosen.Mods.SequenceEqual(theirs.Mods)?L.S("Другой набор или порядок модов"):L.S("Наборы совпадают");
                }
                row.T(result,307,39,326,14,result==L.S("Наборы совпадают")?Mint:Gold);
                row.Action(L.S("Сравнить"),638,14,145,46,()=>LobbyCompare(user,chosen),"next");
            }
        }
        paintFriendDialog=Paint;Paint();
        c.Action(L.S("Друзья"),31,616,195,51,()=>OpenContacts(),"back");
        c.Action(L.S("Обновить"),239,616,191,51,()=>Lobby(chosen,offset),"refresh",false,true,Mint);
        if(chosen.Mods.Length>0)c.Action(L.S("Синхронизировать моды"),474,616,353,51,()=>SyncMods(chosen.Mods,()=>Lobby(chosen)),"download");
    }
    static string Mismatch(MatchReport check)=>!check.Installed?L.S("Нужна установка ARK"):!check.VersionOk?L.S("Другая версия игры"):
        !check.MapOk?L.S("Нет карты"):L.F($"Не хватает модов — {check.Missing.Length}");
    void LobbyCompare(ContactView user,Together chosen)
    {
        if(user.Lobby is not {} info)return;
        void Back()=>Lobby(chosen);
        if(!info.Complete){
            Info(L.S("Нужно приглашение"),L.F($"В профиле {info.Count} модов. Для набора больше 20 попроси у друга приглашение ARK Lite."),Back,L.S("Назад"));return;
        }
        var target=info.AsProfile();
        var comparison=MatchReport.Compare(target,installed,ReadyMods(),complete:preview?true:null);
        var c=Dialog(L.S("Сравнить с другом"),774,554,Back);
        c.T(user.Nick+"   ·   "+(info.Ready?L.S("Готов"):L.S("Готовится")),30,73,710,17,Mint,600);
        void LineAt(int y,string key,string value,bool ok){
            c.T(key,31,y,185,15,Sub);c.T(value,225,y,520,15,ok?Text:Gold,600).ToolTip=value;
        }
        LineAt(122,L.S("Карта"),chosen.World.Label+"   →   "+target.World.Label,comparison.MapOk&&target.Map==chosen.Map);
        LineAt(169,L.S("Версия"),installed?.BranchId+" "+installed?.Version+"   →   "+info.Branch+" "+info.Version,comparison.VersionOk);
        LineAt(216,L.S("Сборка"),(installed?.Build.ToString()??"—")+"   →   "+info.Build,info.Build==0||info.Build==installed?.Build);
        LineAt(263,L.S("Порядок модов"),target.Mods.Length==0?"—":string.Join(", ",target.Mods),chosen.Mods.SequenceEqual(target.Mods));
        LineAt(310,L.S("На диске"),comparison.Ready?L.S("Всё готово"):Mismatch(comparison),comparison.Ready);
        c.Para(L.S("Выбор набора действует только в лобби. Профили сервера и подписки Steam останутся без изменений."),31,368,708,65,15,Sub);
        c.Action(L.S("Назад"),31,469,146,52,Back,"back");
        if(target.Mods.Length>0)c.Action(L.S("Моды Steam"),188,469,231,52,()=>SyncMods(target.Mods,()=>LobbyCompare(user,chosen)),"download");
        c.Action(L.S("Выбрать набор"),431,469,312,52,()=>{PublishLobby(null,false);Lobby(target);},"check",true);
    }
}
