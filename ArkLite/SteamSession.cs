using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using SteamKit2;
using SteamKit2.Authentication;
using Cdn=SteamKit2.CDN;
namespace ArkLite;

internal record Published(Pack Pack,ulong Gid,long Size,long Network,string Branch);
internal record ReleaseInfo(uint Build,Published[] Depots,uint App=Catalog.App);
internal record Entitlement(Published Source,DepotManifest Manifest);

/// <summary>Short-lived Steam client. Only the dedicated ASA opt-in can persist a QR session.</summary>
internal sealed partial class SteamSession : IAsyncDisposable
{
    readonly SteamClient client;
    readonly SteamUser user;
    readonly SteamApps apps;
    readonly SteamContent content;
    readonly Cdn.Client cdn;
    readonly CancellationTokenSource lifetime=new();
    readonly CallbackManager callbacks;
    readonly TaskCompletionSource connected=new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly TaskCompletionSource<SteamUser.LoggedOnCallback> logged=new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly Dictionary<uint,byte[]> access=new();
    readonly ConcurrentDictionary<(uint,string),SteamContent.CDNAuthToken> serviceTokens=new();
    readonly Task pump;
    Cdn.Server[] servers=[];
    readonly ConcurrentDictionary<uint,Cdn.Server[]> routes=new();
    int nextServer;
    bool authenticated;
    uint transferApp;
    internal ulong Owner {get;private set;}
    internal int ServerCount=>servers.Length;
    internal static SteamClient NewClient(bool webSocket)
    {
        if(!webSocket)return new SteamClient();
        return new SteamClient(SteamConfiguration.Create(o=>o.WithProtocolTypes(ProtocolTypes.WebSocket)
            .WithConnectionTimeout(TimeSpan.FromSeconds(16))));
    }
    internal SteamSession(bool webSocket=false)
    {
        client=NewClient(webSocket);
        user=client.GetHandler<SteamUser>()!;
        apps=client.GetHandler<SteamApps>()!;
        content=client.GetHandler<SteamContent>()!;
        callbacks=new CallbackManager(client);
        cdn=new Cdn.Client(client);
        callbacks.Subscribe<SteamClient.ConnectedCallback>(_=>{connected.TrySetResult();});
        callbacks.Subscribe<SteamUser.LoggedOnCallback>(m=>{logged.TrySetResult(m);});
        callbacks.Subscribe<SteamClient.DisconnectedCallback>(_=>{Disconnect();});
        callbacks.Subscribe<SteamUser.LoggedOffCallback>(_=>{Disconnect();});
        pump=Task.Run(async()=>{
            try{while(!lifetime.IsCancellationRequested)await callbacks.RunWaitCallbackAsync(lifetime.Token);}
            catch(OperationCanceledException) when(lifetime.IsCancellationRequested){}
            catch(Exception){Disconnect();}
        });
    }
    void Disconnect()
    {
        connected.TrySetException(Expired());
        logged.TrySetException(Expired());
        lifetime.Cancel();
    }
    static IOException Expired()=>new(L.S("Соединение со Steam прервалось. Возобнови установку, готовые файлы сохранятся."));
    internal static async Task<SteamSession> OpenAsync(Action<string?> qr,Action<string> status,CancellationToken ct)
    {
        for(int n=0;;n++){
            ct.ThrowIfCancellationRequested();
            var instance=new SteamSession(n==1);
            bool visible=false;
            try{
                status(n==0?L.S("Подключаюсь к Steam…"):L.F($"Повторное подключение к Steam  ·  {n+1} из 3"));
                await instance.ConnectAsync(code=>{if(code!=null)visible=true;qr(code);},ct);
                return instance;
            }catch(Exception e){
                await instance.DisposeAsync();
                if(visible||n>=2||ct.IsCancellationRequested||e is not (IOException or TimeoutException or HttpRequestException or TaskCanceledException))throw;
                await Task.Delay(TimeSpan.FromSeconds(n+2),ct);
            }
        }
    }
    internal async Task ConnectAsync(Action<string?> qr,CancellationToken cancel,Action<AsaGrant>? remember=null)
    {
        await ConnectTransportAsync(cancel);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel,lifetime.Token);
        timeout.CancelAfter(TimeSpan.FromMinutes(4));
        var auth=await client.Authentication.BeginAuthSessionViaQRAsync(new AuthSessionDetails{
            DeviceFriendlyName="ARK Lite · "+Environment.MachineName,
            IsPersistentSession=remember!=null
        }).WaitAsync(TimeSpan.FromSeconds(35),timeout.Token);
        void Present(){
            if(!Uri.TryCreate(auth.ChallengeURL,UriKind.Absolute,out var uri) ||
                uri.Scheme!="https" || !uri.Host.Equals("s.team",StringComparison.OrdinalIgnoreCase) ||
                !uri.AbsolutePath.StartsWith("/q/",StringComparison.Ordinal))
                throw new InvalidDataException(L.S("Steam вернул неизвестный формат QR-кода. Используй установку через клиент."));
            qr(auth.ChallengeURL);
        }
        try {
            auth.ChallengeURLChanged=Present;
            Present();
            var result=await auth.PollingWaitForResultAsync(timeout.Token);
            qr(null);
            user.LogOn(new SteamUser.LogOnDetails{
                Username=result.AccountName,AccessToken=result.RefreshToken,
                ShouldRememberPassword=remember!=null,MachineName="ARK Lite",LoginID=(uint)Random.Shared.Next(100000,int.MaxValue)
            });
            await FinishAsync(timeout.Token,remember==null);
            Owner=client.SteamID?.ConvertToUInt64()??0;
            if(Owner==0)throw Expired();
            authenticated=true;
            if(remember!=null){
                timeout.Token.ThrowIfCancellationRequested();
                var grant=new AsaGrant{Owner=Owner,Account=result.AccountName,Refresh=result.RefreshToken};
                grant.Check(Owner);remember(grant);
            }
        }
        catch(OperationCanceledException) when(!cancel.IsCancellationRequested){throw new IOException(L.S("Сеанс входа завершён. Получи новый QR-код."));}
        finally{auth.ChallengeURLChanged=null;qr(null);}
    }
    // A one-time download always uses the ordinary non-persistent QR flow.
    // Registration returns only the newly approved session to the consent screen.
    internal static async Task<AsaGrant> EnrollAsync(Action<string?> qr,ulong owner,CancellationToken token)
    {
        AsaGrant? approved=null;
        await using var session=new SteamSession(true);
        await session.ConnectAsync(qr,token,g=>approved=g);
        token.ThrowIfCancellationRequested();
        if(approved==null||approved.Owner!=owner)throw new IOException(L.S("Подтверди вход с того же аккаунта Steam, на котором установлена Ascended."));
        return approved;
    }
    internal static bool NeedFreshApproval(EResult result)=>result is EResult.Expired or EResult.Revoked or
        EResult.InvalidPassword or EResult.AccountLogonDenied or EResult.AccountLoginDeniedNeedTwoFactor or
        EResult.CachedCredentialInvalid or EResult.RequirePasswordReEntry or EResult.ExpiredLoginAuthCode or
        EResult.InvalidLoginAuthCode or EResult.AccountLogonDeniedNoMail or EResult.InvalidSteamID or
        EResult.AccountLogonDeniedVerifiedEmailRequired or EResult.AccountLockedDown or EResult.AccountDeleted or
        EResult.AccountNotFound or EResult.RestrictedDevice or EResult.IPLoginRestrictionFailed or
        EResult.AccessDenied or EResult.InvalidSignature or EResult.InvalidParam or EResult.AccountDisabled;
    internal static async Task<SteamSession> ForAutomaticAsync(AsaGrant grant,ulong owner,CancellationToken ct)
    {
        grant.Check(owner);
        var session=new SteamSession(true);
        try{
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(100));
            await session.ConnectTransportAsync(timeout.Token);
            session.user.LogOn(new SteamUser.LogOnDetails{Username=grant.Account,AccessToken=grant.Refresh,
                ShouldRememberPassword=true,MachineName="ARK Lite",LoginID=(uint)Random.Shared.Next(100000,int.MaxValue)});
            await session.FinishAsync(timeout.Token,saved:true);
            session.Owner=session.client.SteamID?.ConvertToUInt64()??0;
            if(session.Owner==0||session.Owner!=owner)throw new AsaAuthExpired();
            session.authenticated=true;
            return session;
        }catch(Exception ex){
            await session.DisposeAsync();
            ct.ThrowIfCancellationRequested();
            if(ex is AsaAuthExpired)throw;
            // Never display an exception originating from a saved login.
            throw new IOException(L.S("Не удалось подключиться к Steam. Повторю проверку позже."));
        }
    }
    async Task ConnectTransportAsync(CancellationToken cancel)
    {
        client.Connect();
        await connected.Task.WaitAsync(TimeSpan.FromSeconds(45),cancel);
    }
    async Task FinishAsync(CancellationToken token,bool includeServers=true,bool saved=false)
    {
        var login=await logged.Task.WaitAsync(TimeSpan.FromSeconds(45),token);
        if(saved&&NeedFreshApproval(login.Result))throw new AsaAuthExpired();
        if(login.Result!=EResult.OK)throw new IOException(L.F($"Steam не разрешил вход ({login.Result}). Попробуй через обычный клиент."));
        // Reading the public version does not depend on a CDN being available.
        if(!includeServers)return;
        var available=await DirectoryAsync(client,content,login.CellID,token);
        servers=available.Where(s=>s.Type is "SteamCache" or "CDN" && !s.UseAsProxy &&
            !string.IsNullOrWhiteSpace(s.Host) && s.Protocol==Cdn.Server.ConnectionProtocol.HTTPS &&
            (s.AllowedAppIds==null || !s.AllowedAppIds.Any() || s.AllowedAppIds.Contains(Catalog.App) ||
             s.AllowedAppIds.Contains(AsaInstall.Id) || AsaCatalog.Packs.Any(p=>p.Dlc>0&&s.AllowedAppIds.Contains(p.Dlc))))
            .OrderBy(s=>s.WeightedLoad).ToArray();
        if(servers.Length==0)throw new IOException(L.S("Steam не вернул доступные защищённые серверы загрузки. Повтори позже или используй клиент Steam."));
    }
    internal static async Task<Cdn.Server[]> DirectoryAsync(SteamClient session,SteamContent service,uint cell,CancellationToken token)
    {
        try{
            var cm=await service.GetServersForSteamPipe(cell,80).WaitAsync(TimeSpan.FromSeconds(15),token);
            if(cm.Any(h=>h.Protocol==Cdn.Server.ConnectionProtocol.HTTPS))return cm.ToArray();
        }
        catch(Exception e)when(!token.IsCancellationRequested&&e is TimeoutException or TaskCanceledException or AsyncJobFailedException or IOException){}
        token.ThrowIfCancellationRequested();
        var backup=await ContentServerDirectoryService.LoadAsync(session.Configuration,cell,80,token)
            .WaitAsync(TimeSpan.FromSeconds(25),token);
        return backup.ToArray();
    }
    // A version check needs no QR. An anonymous session cannot enter PrepareAsync.
    internal async Task PublicInfoAsync(CancellationToken token,bool includeServers=false)
    {
        await ConnectTransportAsync(token);
        user.LogOnAnonymous();
        await FinishAsync(token,includeServers);
    }
    internal async Task<ReleaseInfo> ReleaseAsync(Selection sel,CancellationToken token)
    {
        sel.Validate();
        if(lifetime.IsCancellationRequested)throw Expired();
        // Fetch the base game and its selected DLC products in a single Steam
        // metadata batch. Ignore unrelated records and refuse incomplete replies.
        uint[] ids=sel.Ascended?[sel.App,..sel.Items.Where(p=>p.Dlc!=0).Select(p=>p.Dlc)]:[sel.App];
        var tokens=await apps.PICSGetAccessTokens(ids,Array.Empty<uint>()).ToTask().WaitAsync(TimeSpan.FromSeconds(30),token);
        var requests=ids.Select(id=>new SteamApps.PICSRequest(id,tokens.AppTokens.GetValueOrDefault(id))).ToArray();
        var results=await apps.PICSGetProductInfo(requests,Array.Empty<SteamApps.PICSRequest>()).ToTask()
            .WaitAsync(TimeSpan.FromSeconds(45),token);
        var products=new Dictionary<uint,KeyValue>();
        if(results.Results!=null)
            foreach(var product in results.Results.SelectMany(x=>x.Apps.Values))
                if(ids.Contains(product.ID)&&product.KeyValues!=null&&!products.TryAdd(product.ID,product.KeyValues))
                    throw new InvalidDataException(L.S("Состав пакетов Steam изменился."));
        return JoinedRelease(sel,products);
    }
    internal static ReleaseInfo JoinedRelease(Selection sel,IReadOnlyDictionary<uint,KeyValue> products)
    {
        sel.Validate();
        if(!products.TryGetValue(sel.App,out var root)||root["depots"].Children.Count==0)
            throw new IOException(L.S("Steam не вернул данные ARK. Проверь доступ к игре."));
        var depots=root["depots"];
        string branch=sel.Branch.Id();
        var build=depots["branches"][branch]["buildid"].AsUnsignedInteger();
        if(build==0)throw new IOException(L.S("Ветка ")+branch+L.S(" сейчас недоступна в Steam."));
        var result=new List<Published>();
        foreach(var pack in sel.Items){
            // Each Ascended DLC has its own product. Never fall back to a stale
            // entry in the base game, or change the returned Steam data.
            uint app=sel.Ascended&&pack.Dlc!=0?pack.Dlc:sel.App;
            if(!products.TryGetValue(app,out var entry))
                throw new IOException(L.F($"Нет файлов {pack.Title} для ветки {branch}. Сними выбор этой карты или смени версию."));
            var depot=entry["depots"][pack.Depot.ToString(CultureInfo.InvariantCulture)];
            var branchInfo=depot["manifests"][branch];
            var gid=branchInfo["gid"].AsUnsignedLong();
            if(gid==0)throw new IOException(L.F($"Нет файлов {pack.Title} для ветки {branch}. Сними выбор этой карты или смени версию."));
            if(pack.Dlc!=0 && depot["dlcappid"].AsUnsignedInteger()!=pack.Dlc)
                throw new IOException(L.F($"Изменился состав дополнения {pack.Title}. Воспользуйся установкой через Steam."));
            result.Add(new(pack,gid,branchInfo["size"].AsLong(),branchInfo["download"].AsLong(),branch));
        }
        return new(build,result.ToArray(),sel.App);
    }
    uint DeliveryApp(uint depot)=>transferApp==AsaInstall.Id&&depot!=AsaInstall.Base?depot:transferApp;
    internal async Task<Entitlement[]> PrepareAsync(ReleaseInfo release,Action<string> progress,CancellationToken token)
    {
        if(!authenticated||Owner==0)throw new InvalidOperationException(L.S("Требуется вход в Steam."));
        if(transferApp!=0||release.App is not (Catalog.App or AsaInstall.Id)||release.Depots.Length==0||
            release.Depots.Any(d=>!(release.App==AsaInstall.Id?AsaCatalog.Packs:Catalog.Packs).Contains(d.Pack)))
            throw new InvalidDataException(L.S("Состав пакетов Steam изменился."));
        transferApp=release.App;
        foreach(var d in release.Depots) {
            progress(L.S("Проверяю доступ · ")+d.Pack.Title);
            var reply=await apps.GetDepotDecryptionKey(d.Pack.Depot,DeliveryApp(d.Pack.Depot)).ToTask().WaitAsync(TimeSpan.FromSeconds(40),token);
            if(reply.Result!=EResult.OK||reply.DepotID!=d.Pack.Depot||reply.DepotKey is not {Length:>0})
                throw new IOException(d.Pack.Dlc==0 ? transferApp==AsaInstall.Id?L.S("Steam не подтвердил лицензию на Ascended."):L.S("Steam не подтвердил доступ к ARK: Survival Evolved. Проверь лицензию на этом аккаунте.") :
                    L.F($"Steam не дал доступ к {d.Pack.Title}. Добавь DLC в библиотеку или убери карту из списка."));
            access.Add(d.Pack.Depot,reply.DepotKey);
        }
        var result=new List<Entitlement>();
        foreach(var d in release.Depots) {
            progress(L.S("Получаю список файлов · ")+d.Pack.Title);
            uint depot=d.Pack.Depot;
            ulong code=await content.GetManifestRequestCode(depot,DeliveryApp(depot),d.Gid,d.Branch).WaitAsync(TimeSpan.FromSeconds(35),token);
            if(code==0)throw new IOException(L.F($"Steam не разрешил загрузку {d.Pack.Title} для этой версии."));
            var manifest=await FetchAsync(depot,(s,k)=>cdn.DownloadManifestAsync(depot,d.Gid,code,s,access[depot],null,k),token);
            if(manifest.DepotID!=depot||manifest.ManifestGID!=d.Gid||manifest.FilenamesEncrypted||manifest.Files is not {Count:>0})
                throw new InvalidDataException(L.S("Steam прислал другой список файлов. Повтори попытку."));
            result.Add(new(d,manifest));
        }
        return result.ToArray();
    }
    internal Task<int> ReadAsync(uint depot,DepotManifest.ChunkData chunk,byte[] buffer,CancellationToken token)
    {
        if(!authenticated||!access.ContainsKey(depot))throw new InvalidOperationException(L.S("Нет доступа к выбранным файлам."));
        return FetchAsync(depot,(s,k)=>cdn.DownloadDepotChunkAsync(depot,chunk,s,buffer,access[depot],null,k),token);
    }
    async Task<T> FetchAsync<T>(uint id,Func<Cdn.Server,string?,Task<T>> read,CancellationToken token)
    {
        var available=routes.GetOrAdd(id,dep=>servers.Where(s=>s.AllowedAppIds==null||!s.AllowedAppIds.Any()||
            s.AllowedAppIds.Contains(DeliveryApp(dep))||s.AllowedAppIds.Contains(transferApp)).Take(12).ToArray());
        if(available.Length==0)throw new IOException(L.S("Steam не вернул доступные защищённые серверы загрузки. Повтори позже или используй клиент Steam."));
        for(int attempt=0;attempt<6;attempt++){
            token.ThrowIfCancellationRequested();
            if(lifetime.IsCancellationRequested)throw Expired();
            var server=available[(int)((uint)Interlocked.Increment(ref nextServer)%(uint)available.Length)];
            var key=(id,server.Host!);
            string? auth=serviceTokens.TryGetValue(key,out var at) && at.Expiration>DateTime.UtcNow.AddMinutes(1) ? at.Token : null;
            try{
                try{return await read(server,auth);}
                catch(SteamKitWebRequestException ex) when(ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    var fresh=await content.GetCDNAuthToken(DeliveryApp(id),id,server.Host!).WaitAsync(TimeSpan.FromSeconds(30),token);
                    if(fresh.Result==EResult.OK) {
                        serviceTokens[key]=fresh;
                        return await read(server,fresh.Token);
                    }
                    throw;
                }
            }
            catch(Exception ex) when(ex is IOException or HttpRequestException or SteamKitWebRequestException or TimeoutException or InvalidDataException or TaskCanceledException){
                token.ThrowIfCancellationRequested();
                if(attempt<5)await Task.Delay(400*(1<<attempt),token);
            }
        }
        throw new IOException(L.S("Не удалось получить данные с серверов Steam. Проверь соединение и возобнови загрузку."));
    }
    public async ValueTask DisposeAsync()
    {
        lifetime.Cancel();
        try{if(client.IsConnected)client.Disconnect();}catch(InvalidOperationException){}
        try{await pump;}catch(OperationCanceledException){}
        foreach(var bytes in access.Values)CryptographicOperations.ZeroMemory(bytes);
        access.Clear();serviceTokens.Clear();
        cdn.Dispose();
        lifetime.Dispose();
    }
}
