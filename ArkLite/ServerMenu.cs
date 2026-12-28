using System.Text.RegularExpressions;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed record OnlinePlayer(string Id,string Name);

internal static class ServerMenu
{
    internal static readonly string[] Hours=["06:00","12:00","18:00","00:00"];
    internal static bool Permitted(string command)=>
        command is "CE start_rain" or "CE stop_rain" or "CE start_sandstorm" or "CE stop_sandstorm" ||
        Hours.Any(hour=>command=="SetTimeOfDay "+hour+":00") ||
        Regex.IsMatch(command,@"\AKickPlayer 7656[0-9]{13}\z",RegexOptions.CultureInvariant);
    internal static OnlinePlayer[] Players(string reply)
    {
        var found=new Dictionary<string,OnlinePlayer>();
        foreach(var line in reply.Split('\n').Take(500)){
            if(line.Length>256)continue;
            var match=Regex.Match(line.Trim(),@"^\d{1,4}\.\s*(.{1,100}),\s*(7656[0-9]{13})$");
            if(!match.Success)continue;
            var name=new string(match.Groups[1].Value.Where(ch=>!char.IsControl(ch)&&char.GetUnicodeCategory(ch)!=UnicodeCategory.Format).ToArray()).Trim();
            string id=match.Groups[2].Value;
            if(name!=""&&found.Count<200)found.TryAdd(id,new(id,name));
        }
        return found.Values.ToArray();
    }
}

internal sealed partial class Launcher
{
    void AdminPanel(OnlinePlayer[]? people=null,string? notice=null,LocalServer? observed=null)
    {
        if(hostPlan is not {} plan||ServerRoot is not {} root)return;
        var host=preview?null:LocalServer.Find(root);
        if(host!=observed)people=null;
        if(preview)people=[new("76561198000000001","Raptor"),new("76561198000000002","Sky")];
        var c=Dialog(L.S("Управление миром"),822,695);
        c.T(plan.Info.World.Label+"     ·     "+plan.Info.Name+"     ·     RCON "+plan.ConsolePort,31,71,757,16,Mint,600);
        var pass=c.Secret(L.S("Пароль RCON · только для этого запроса"),31,119,442);
        void Run(string command,OnlinePlayer? kick=null){
            if(preview)return;
            if(host==null){Info(L.S("Сервер не запущен"),L.S("Сначала открой сервер из выбранной папки."));return;}
            string password=pass.Password;pass.Clear();
            void Apply(){
                WorkTask(async j=>{
                    if(kick!=null){
                        var fresh=await ConsoleRcon.Send(host,plan.ConsolePort,password,"ListPlayers",j.Token);
                        if(!ServerMenu.Players(fresh).Contains(kick))throw new IOException(L.S("Список игроков изменился. Обнови его и повтори."));
                    }
                    var reply=await ConsoleRcon.Send(host,plan.ConsolePort,password,command,j.Token,panel:true);
                    var online=command=="ListPlayers"?ServerMenu.Players(reply):kick!=null?null:people;
                    string status=command=="ListPlayers"&&online is {Length:>0}?L.F($"В сети — {online.Length}"):
                        string.IsNullOrWhiteSpace(reply)?L.S("Команда отправлена. Сервер не вернул текст."):reply.Trim();
                    return ()=>AdminPanel(online,status,host);
                },false);
            }
            if(kick==null)Apply();
            else Question(L.S("Отключить игрока?"),kick.Name+"\nSteam ID   "+kick.Id+"\n"+L.S("Игрок сможет подключиться снова."),
                L.S("Отключить"),Apply,()=>AdminPanel(people,notice,host));
        }
        c.Action(L.S("Обновить игроков"),490,143,299,46,()=>Run("ListPlayers"),"people",true);
        var list=people??[];
        var player=c.SelectOne(L.S("Игроки"),list.Length==0?[L.S("Обнови список игроков")]:list.Select(p=>p.Name+"   ·   "+p.Id).ToArray(),0,31,213,442);
        player.IsEnabled=list.Length>0;
        c.Action(L.S("Отключить игрока"),490,237,299,46,()=>{
            if(player.SelectedIndex<0||player.SelectedIndex>=list.Length)return;
            var chosen=list[player.SelectedIndex];
            Run("KickPlayer "+chosen.Id,chosen);
        },"",false,false,Danger).IsEnabled=list.Length>0;
        c.T(L.S("Время в игре"),32,305,750,15,Sub,600);
        for(int i=0;i<ServerMenu.Hours.Length;i++){
            var hour=ServerMenu.Hours[i];
            c.Action(hour,31+193*i,334,179,48,()=>Run("SetTimeOfDay "+hour+":00"));
        }
        bool desert=plan.Info.Map=="ScorchedEarth_P";
        bool weather=desert||plan.Info.Map is "TheIsland" or "Ragnarok" or "TheCenter";
        if(weather){
            string mode=desert?"sandstorm":"rain";
            c.Action(desert?L.S("Песчаная буря"):L.S("Начать дождь"),31,402,372,46,()=>Run("CE start_"+mode));
            c.Action(desert?L.S("Остановить бурю"):L.S("Остановить дождь"),417,402,372,46,()=>Run("CE stop_"+mode));
        }else c.T(L.S("На этой карте нет быстрых команд погоды."),32,412,749,16,Sub);
        c.Box(31,471,758,106,Card,10);
        var msg=notice??L.S("Нужен включённый RCON на этом ПК. После каждой команды пароль очищается. Проверь результат в игре.");
        c.Para(msg.Length>190?msg[..187]+"…":msg,49,486,719,78,15,notice==null?Sub:Text);
        c.Action(L.S("Консоль и игроки"),31,610,295,51,()=>ConsoleView(),"console");
        c.Action(L.S("Сохранить мир"),500,610,289,51,()=>Run("SaveWorld"),"save",false,false,Mint);
    }
}
