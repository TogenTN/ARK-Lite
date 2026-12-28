namespace ArkLite;
internal sealed partial class Launcher
{
    void QuickStart()
    {
        if(Busy()||hostPlan is not {} plan||ServerRoot is not {} root)return;
        if(!preview){
            if(installed?.Complete!=true||installed.Lib.IsTransferring){
                Info(L.S("Steam ещё не закончил"),L.S("Заверши установку и проверку файлов в Steam."));return;
            }
            if(plan.RatesUnconfirmed){RateEditor(plan);return;}
            if(plan.HasSensitive&&!GameSettings.AdminConfigured(root)||plan.RequiresJoinSecret&&!GameSettings.JoinConfigured(root)){
                Info(L.S("Защита сервера"),L.S("В BAT есть пароли. Задай их один раз в настройках защиты. Лаунчер не переносит пароли из BAT."),SecurityDialog,L.S("Защита"));return;
            }
            var match=MatchReport.Compare(plan.Info,installed,Workshop.Ready(installed.Lib.Game));
            if(!match.VersionOk||!match.MapOk){ApplyInvite(plan.Info);return;}
            if(match.Missing.Length>0){
                Info(L.S("Проверь моды"),L.S("В клиенте не хватает модов. ")+string.Join(", ",match.Missing.Take(10)),()=>ModsPage(false),L.S("Открыть моды"));return;
            }
        }
        BeforeGame(plan.Info.Mods,()=>ConfirmStart(false,play:true));
    }
    void EnterLocal(ServerPlan plan,LocalServer? launched=null)
    {
        if(Busy())return;
        const string host="127.0.0.1";
        var p=plan.Info;
        void Manual(string note="")=>AskJoin(host,p.GamePort,p.QueryPort,p.Name,note,local:plan);
        if(preview){Manual();return;}
        if(installed?.Complete!=true||installed.Lib.IsTransferring){NeedGame();return;}
        if(launched==null||SteamFiles.Running("ShooterGame")){Manual();return;}
        RunOperation(async job=>{
            var start=Stopwatch.StartNew();
            using var server=launched.Open();
            while(start.Elapsed<TimeSpan.FromMinutes(5)){
                job.Token.ThrowIfCancellationRequested();
                if(server.HasExited)throw new IOException(L.S("Сервер завершился при старте. Проверь журнал игры."));
                job.Report(new(L.S("Мир загружается"),L.S("Жду ответа ARK. Когда карта будет готова, открою подключение в Steam.")),true);
                ServerView? found=null;
                try{found=await ServerQuery.One(host,p.QueryPort,false,job.Token);}
                catch(Exception ex)when(ex is IOException or InvalidDataException or System.Net.Sockets.SocketException){}
                job.Token.ThrowIfCancellationRequested();
                if(found!=null&&!server.HasExited){
                    if(Worlds.Find(found.Map)?.Code!=p.Map)return ()=>Manual(L.S("Сейчас сервер сообщает другую карту — ")+found.Map+". ");
                    return ()=>{
                        using var check=launched.Open();
                        if(check.HasExited||SteamFiles.Running("ShooterGame")){Manual();return;}
                        BeforeGame(p.Mods,()=>SteamFiles.Open(Listing.Steam(host,p.QueryPort)));
                    };
                }
                await Task.Delay(2200,job.Token);
            }
            return ()=>Manual(L.S("Сервер ещё не ответил. Дождись загрузки карты. "));
        },extra:true,pausable:false,kind:Operation.Starting);
    }
}
