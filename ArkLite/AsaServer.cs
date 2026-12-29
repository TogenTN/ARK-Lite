using System.Net.NetworkInformation;
using System.Text.RegularExpressions;
using ArkLite.Delta;
namespace ArkLite;

internal sealed record AsaMap(uint Depot,string Code)
{
    internal string Title=>AsaCatalog.Packs.Single(p=>p.Depot==Depot).Title;
    internal static readonly AsaMap[] All=[
        new(2399831,"TheIsland_WP"),new(2827030,"TheCenter_WP"),new(2849450,"ScorchedEarth_WP"),
        new(3059650,"Aberration_WP"),new(3349320,"Extinction_WP"),new(3483400,"Astraeos_WP"),
        new(3675020,"Ragnarok_WP"),new(3583650,"LostColony_WP"),new(3982310,"Valguero_WP"),
        new(4558470,"Genesis_WP"),new(4558490,"Dragontopia_WP")
    ];
    internal static AsaMap Get(uint depot)=>All.SingleOrDefault(m=>m.Depot==depot)??
        throw new InvalidDataException(L.S("Карта не входит в список поддерживаемых карт ARK."));
}
internal sealed record AsaRates(Rates Values,Dictionary<string,decimal>? Extra,bool? Solo)
{
    internal ServerPlan Draft()=> (ServerPlan.Default with{Rates=Values,Tweaks=Extra,SinglePlayer=Solo}).Checked();
    internal static AsaRates From(ServerPlan plan)=>new(plan.Rates,plan.Tweaks,plan.SinglePlayer);
}
internal sealed record AsaProfile(string Name,uint Map,int Port,int Slots,uint[] Mods,AsaRates? Rates=null)
{
    internal static AsaProfile Initial=>new("ARK Lite",AsaInstall.Base,7777,8,[]);
    internal AsaProfile Checked()
    {
        _=AsaMap.Get(Map);_=Verified.Port(Port.ToString(CultureInfo.InvariantCulture),true);
        if(Slots is <1 or >250||Mods==null||Mods.Length>200||Mods.Any(i=>i==0||i>int.MaxValue)||Mods.Distinct().Count()!=Mods.Length)
            throw new InvalidDataException(L.S("Некорректные настройки сервера."));
        if(Rates!=null)_=Rates.Draft();
        return this with{Name=Verified.Label(Name)};
    }
    static string Location(AsaInstall game)=>Path.Combine(game.Lib.For(AsaInstall.Id).Work,"server-profile-v1.json");
    internal static AsaProfile Load(AsaInstall game)
    {
        var file=Location(game);PathRules.CheckNoLinks(file);
        return File.Exists(file)?LocalStore.Read<AsaProfile>(file,131072).Checked():Initial;
    }
    internal void Save(AsaInstall game)
    {
        if(!game.Lib.IsAsa||PatchLedger.Pending(game.Lib))throw PatchLedger.Damaged();
        LocalStore.Save(Location(game),Checked());
    }
    internal string[] Arguments()
    {
        var p=Checked();
        var args=new List<string>{
            AsaMap.Get(p.Map).Code+"?listen?SessionName="+p.Name,
            "-Port="+p.Port.ToString(CultureInfo.InvariantCulture),"-WinLiveMaxPlayers="+p.Slots.ToString(CultureInfo.InvariantCulture),
            "-server","-log"
        };
        if(p.Mods.Length>0)args.Add("-mods="+string.Join(',',p.Mods));
        return args.ToArray();
    }
}
internal sealed record AsaServer(Library Lib,uint State,uint Build,uint Target,bool Transferring,bool Present)
{
    internal const uint Id=2430930;
    internal const string Folder="ARK Survival Ascended Dedicated Server";
    internal const string Binary=@"ShooterGame\Binaries\Win64\ArkAscendedServer.exe";
    internal string Root=>Path.Combine(Lib.Apps,"common",Folder);
    internal string Executable=>Path.Combine(Root,Binary);
    internal bool Ready=>Present&&State==4&&Build!=0&&!Transferring&&(Target==0||Target==Build);
    internal static AsaServer? Find(IEnumerable<Library> libs)=>libs.Select(Read).Where(s=>s!=null)
        .OrderByDescending(s=>s!.Ready).ThenByDescending(s=>s!.Present).FirstOrDefault();
    internal static AsaServer? Read(Library lib)
    {
        var path=Path.Combine(lib.Apps,"appmanifest_2430930.acf");
        PathRules.CheckNoLinks(path);
        if(!File.Exists(path))return null;
        var meta=SteamFiles.ReadKv(path);
        if(meta["appid"].AsUnsignedInteger()!=Id||!StringComparer.OrdinalIgnoreCase.Equals(meta["installdir"].Value,Folder))
            throw new InvalidDataException(L.S("Проверь папку выделенного сервера Ascended в Steam."));
        var exe=Path.Combine(lib.Apps,"common",Folder,Binary);
        PathRules.CheckNoLinks(exe);
        bool pending=false;
        foreach(var sub in new[]{"downloading","temp"}){
            var dir=Path.Combine(lib.Apps,sub,"2430930");PathRules.CheckNoLinks(dir);
            pending|=File.Exists(dir)||Directory.Exists(dir)&&Directory.EnumerateFileSystemEntries(dir).Any();
        }
        return new(lib.For(AsaInstall.Id),meta["StateFlags"].AsUnsignedInteger(),meta["buildid"].AsUnsignedInteger(),
            meta["TargetBuildID"].AsUnsignedInteger(),pending||meta["BytesToStage"].AsLong()!=meta["BytesStaged"].AsLong()||
            meta["BytesDownloaded"].AsLong()!=meta["BytesToDownload"].AsLong(),File.Exists(exe));
    }
    internal LocalServer? Running()
    {
        var found=new List<LocalServer>();
        foreach(var p in Process.GetProcessesByName("ArkAscendedServer"))using(p){
            try{
                if(p.HasExited||!string.Equals(p.MainModule?.FileName,Executable,StringComparison.OrdinalIgnoreCase))continue;
                var identity=new LocalServer(p.Id,p.StartTime.ToUniversalTime().Ticks,Executable);
                if(!p.HasExited)found.Add(identity);
            }
            catch(Exception ex)when(ex is Win32Exception or InvalidOperationException or NotSupportedException){}
        }
        if(found.Count>1)throw new IOException(L.S("Из этой папки работает несколько серверов. Для управления оставь один."));
        return found.SingleOrDefault();
    }
    internal void Preflight(AsaInstall game,AsaProfile profile,bool canConfigure=false)
    {
        profile.Checked();PathRules.RequireNtfs(Root);PathRules.CheckNoLinks(Executable);
        if(!Ready||Read(Lib)!=this)throw new IOException(L.S("Сначала закончи обновление сервера в Steam."));
        if(!game.Lib.IsAsa||PatchLedger.Pending(game.Lib)||!game.Ready||AsaInstall.Read(game.Lib)?.Mark!=game.Mark||game.Lib.IsTransferring)
            throw new IOException(L.S("Проверь состояние игры в Steam."));
        if(AsaWorlds.Interrupted(Lib,true)!=null)throw new IOException(L.S("Восстановление прервалось"));
        if(!game.Depots.Any(d=>d.Id==profile.Map))throw new IOException(L.S("Для игры на этой карте установи её в Steam."));
        if(SteamFiles.Running("ArkAscendedServer")||SteamFiles.Running("ArkAscendedServer_BE"))
            throw new IOException(L.S("Сервер уже запущен. Второй экземпляр не создаётся."));
        if(IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(p=>p.Port==profile.Port||p.Port==profile.Port+1))
            throw new IOException(L.S("Игровой порт занят. Выбери другой порт."));
        if(!canConfigure&&GameSettings.RconOn(Root)&&!GameSettings.AdminConfigured(Root))
            throw new IOException(L.S("Сначала задай ServerAdminPassword локально в GameUserSettings.ini сервера."));
    }
    internal ServerPlan ReadRates()
    {
        var user=new IniDoc(GameSettings.UserFile(Root,true));var ini=new IniDoc(GameSettings.ServerFile(Root));
        bool unknown=false;
        var values=WorldRates.Items.Take(6).Select(item=>{
            try{return item.Read((item.Game?ini:user).Get(item.Section,item.Key)??"1");}
            catch(InvalidDataException){unknown=true;return 1m;}
        }).ToArray();
        return ServerPlan.Default with{Rates=new(values[0],values[1],values[2],values[3],values[4],values[5]),
            Tweaks=WorldRates.Load(user,ini),RatesUnconfirmed=unknown,
            SinglePlayer=bool.TryParse(ini.Get(GameSettings.ModeSection,"bUseSingleplayerSettings"),out bool on)?on:null};
    }
    internal AsaSaveSession? Configure(AsaProfile profile,string join,bool? saveOnStop=null,bool resetAdmin=false)
    {
        profile.Checked();
        if(!Ready||Read(Lib)!=this||SteamFiles.Running("ArkAscendedServer")||SteamFiles.Running("ArkAscendedServer_BE"))
            throw new IOException(L.S("Сначала останови выделенный сервер."));
        if(join.Length>0&&!Regex.IsMatch(join,@"\A[A-Za-z0-9!@#$%_+.~\-]{8,64}\z",RegexOptions.CultureInvariant))
            throw new InvalidDataException(L.S("Укажи от 8 до 64 латинских букв, цифр или знаков ! @ # $ % _ + . ~ -"));
        if(profile.Rates==null&&join.Length==0&&saveOnStop==null)return null;
        var user=new IniDoc(GameSettings.UserFile(Root,true));var ini=new IniDoc(GameSettings.ServerFile(Root));
        if(join.Length>0)user.Change(new(GameSettings.ServerSection,"ServerPassword",join));
        if(profile.Rates is {} rates){
            var plan=rates.Draft();var basic=plan.Rates.Values();
            for(int i=0;i<6;i++){
                var item=WorldRates.Items[i];
                (item.Game?ini:user).Change(new(item.Section,item.Key,basic[i].ToString("0.######",CultureInfo.InvariantCulture)));
            }
            WorldRates.Write(user,ini,plan);
        }
        var session=saveOnStop.HasValue?AsaSaveSession.Prepare(this,profile,saveOnStop.Value,resetAdmin,user):null;
        IniDoc.Commit("asa",user,ini);
        return session;
    }
    internal ProcessStartInfo StartInfo(AsaProfile profile)
    {
        var start=new ProcessStartInfo(Executable){WorkingDirectory=Path.GetDirectoryName(Executable)!,UseShellExecute=false,CreateNoWindow=false};
        foreach(string arg in profile.Arguments())start.ArgumentList.Add(arg);
        return start;
    }
    internal LocalServer Launch(AsaInstall game,AsaProfile profile,string join,bool? saveOnStop=null,
        bool resetAdmin=false,Action<AsaSaveSession>? onStarted=null)
    {
        Preflight(game,profile,saveOnStop==true);
        using var executable=SingleFile.OpenStable(Executable);
        var session=Configure(profile,join,saveOnStop,resetAdmin);
        Preflight(game,profile);
        using var server=Process.Start(StartInfo(profile))??throw new IOException(L.S("Не удалось запустить сервер."));
        var local=new LocalServer(server.Id,server.StartTime.ToUniversalTime().Ticks,Executable);
        if(session!=null){
            var live=session.StartedOn(this,local);
            onStarted?.Invoke(live);
            // This process is already running. Keep the in-memory receipt if saving
            // the preference fails, so a settings error cannot hide a running server.
            try{live.Remember(this);}
            catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or Win32Exception){}
        }
        return local;
    }
}
