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

/// <summary>Short-lived client that talks directly to Steam. No passwords, cookies, cached credentials or token files.</summary>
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
    internal async Task ConnectAsync(Action<string?> qr,CancellationToken cancel)
    {
        await ConnectTransportAsync(cancel);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel,lifetime.Token);
        timeout.CancelAfter(TimeSpan.FromMinutes(4));
        var auth=await client.Authentication.BeginAuthSessionViaQRAsync(new AuthSessionDetails{
            DeviceFriendlyName="ARK Lite · "+Environment.MachineName,
            IsPersistentSession=false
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
                ShouldRememberPassword=false,MachineName="ARK Lite",LoginID=(uint)Random.Shared.Next(100000,int.MaxValue)
            });
            await FinishAsync(timeout.Token);
            Owner=client.SteamID?.ConvertToUInt64()??0;
            if(Owner==0)throw Expired();
            authenticated=true;
        }
        catch(OperationCanceledException) when(!cancel.IsCancellationRequested){throw new IOException(L.S("Сеанс входа завершён. Получи новый QR-код."));}
        finally{auth.ChallengeURLChanged=null;qr(null);}
    }
    async Task ConnectTransportAsync(CancellationToken cancel)
    {
        client.Connect();
        await connected.Task.WaitAsync(TimeSpan.FromSeconds(45),cancel);
    }
    async Task FinishAsync(CancellationToken token)
    {
        var login=await logged.Task.WaitAsync(TimeSpan.FromSeconds(45),token);
        if(login.Result!=EResult.OK)throw new IOException(L.F($"Steam не разрешил вход ({login.Result}). Попробуй через обычный клиент."));
        var available=await DirectoryAsync(client,content,login.CellID,token);
        servers=available.Where(s=>s.Type is "SteamCache" or "CDN" && !s.UseAsProxy &&
            !string.IsNullOrWhiteSpace(s.Host) && s.Protocol==Cdn.Server.ConnectionProtocol.HTTPS &&
            (s.AllowedAppIds==null || !s.AllowedAppIds.Any() || s.AllowedAppIds.Contains(Catalog.App)))
            .OrderBy(s=>s.WeightedLoad).Take(12).ToArray();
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
    // Public metadata only, used by the test project. Anonymous sessions cannot enter PrepareAsync.
    internal async Task PublicInfoTestAsync(CancellationToken token)
    {
        await ConnectTransportAsync(token);
        user.LogOnAnonymous();
        await FinishAsync(token);
    }
    internal async Task<ReleaseInfo> ReleaseAsync(Selection sel,CancellationToken token)
    {
        sel.Validate();
        if(lifetime.IsCancellationRequested)throw Expired();
        var root=await ProductAsync(sel.App,token);
        if(sel.Ascended){
            // Ascended map depots live under separate DLC products, each with its own public manifest.
            foreach(var map in sel.Items.Where(p=>p.Dlc!=0)){
                var product=await ProductAsync(map.Dlc,token);
                var node=product["depots"][map.Depot.ToString(CultureInfo.InvariantCulture)];
                if(node["dlcappid"].AsUnsignedInteger()!=map.Dlc)
                    throw new IOException(L.F($"Изменился состав дополнения {map.Title}. Воспользуйся установкой через Steam."));
                root["depots"].Children.RemoveAll(p=>p.Name==node.Name);
                root["depots"].Children.Add(node);
            }
        }
        return ParseRelease(sel,root);
    }
    internal async Task<KeyValue> ProductAsync(uint id,CancellationToken token)
    {
        if(id!=Catalog.App&&id!=AsaInstall.Id&&!AsaCatalog.Packs.Any(d=>d.Dlc!=0&&d.Dlc==id))
            throw new InvalidDataException(L.S("Состав пакетов Steam изменился."));
        var t=await apps.PICSGetAccessTokens(id,null).ToTask().WaitAsync(TimeSpan.FromSeconds(30),token);
        t.AppTokens.TryGetValue(id,out ulong appToken);
        var set=await apps.PICSGetProductInfo(new SteamApps.PICSRequest(id,appToken),null).ToTask()
            .WaitAsync(TimeSpan.FromSeconds(45),token);
        var data=set.Results?.SelectMany(s=>s.Apps.Values).FirstOrDefault(p=>p.ID==id);
        if(data==null)throw new IOException(L.S("Steam не вернул данные ARK. Проверь доступ к игре."));
        return data.KeyValues;
    }
    internal static ReleaseInfo ParseRelease(Selection sel,KeyValue root)
    {
        sel.Validate();
        var depots=root["depots"];
        string branch=sel.Branch.Id();
        var build=depots["branches"][branch]["buildid"].AsUnsignedInteger();
        if(build==0)throw new IOException(L.S("Ветка ")+branch+L.S(" сейчас недоступна в Steam."));
        var result=new List<Published>();
        foreach(var pack in sel.Items){
            var depot=depots[pack.Depot.ToString(CultureInfo.InvariantCulture)];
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
        for(int attempt=0;attempt<6;attempt++){
            token.ThrowIfCancellationRequested();
            if(lifetime.IsCancellationRequested)throw Expired();
            var server=servers[(int)((uint)Interlocked.Increment(ref nextServer)%(uint)servers.Length)];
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
