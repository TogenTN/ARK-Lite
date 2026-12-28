using ArkLite;
using SteamKit2;
using System.IO;
using System.Security.Cryptography;
using CDN=SteamKit2.CDN;

internal static partial class Program
{
    // Explicit, isolated live integration test. Valve's free ARK dedicated server, never the paid client.
    // Read a single tiny public text file into memory and discard it after checking against the published manifest.
    static async Task ProbeServer()
    {
        const uint serverApp=376030;
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(125));
        var ct=timeout.Token;
        var c=SteamSession.NewClient(true);
        var user=c.GetHandler<SteamUser>()!;
        var apps=c.GetHandler<SteamApps>()!;
        var content=c.GetHandler<SteamContent>()!;
        var callbacks=new CallbackManager(c);
        var ready=new TaskCompletionSource<uint>(TaskCreationOptions.RunContinuationsAsynchronously);
        callbacks.Subscribe<SteamClient.ConnectedCallback>(_=>{Console.WriteLine("Connected to Steam");user.LogOnAnonymous();});
        callbacks.Subscribe<SteamUser.LoggedOnCallback>(l=>{
            if(l.Result==EResult.OK)ready.TrySetResult(l.CellID);else ready.TrySetException(new IOException(l.Result.ToString()));
        });
        callbacks.Subscribe<SteamClient.DisconnectedCallback>(_=>{ready.TrySetException(new IOException("anonymous connection failed"));});
        var pump=Task.Run(async()=>{try{while(!ct.IsCancellationRequested)await callbacks.RunWaitCallbackAsync(ct);}catch(OperationCanceledException){}});
        try{
            c.Connect();
            var cell=await ready.Task.WaitAsync(ct);
            var servers=await SteamSession.DirectoryAsync(c,content,cell,ct);
            Console.WriteLine("Retrieved "+servers.Length+" CDN endpoints");
            var info=await apps.PICSGetProductInfo(new SteamApps.PICSRequest(serverApp),null).ToTask().WaitAsync(ct);
            var root=info.Results!.SelectMany(x=>x.Apps.Values).Single(x=>x.ID==serverApp).KeyValues;
            var depots=root["depots"].Children.Where(d=>d.Name=="376031" && d["manifests"]["preaquatica"]["gid"].AsUnsignedLong()!=0).ToArray();
            foreach(var d in root["depots"].Children.Where(d=>uint.TryParse(d.Name,out _)))Console.WriteLine($"depot {d.Name} OS={d["config"]["oslist"].Value} {d["manifests"]["preaquatica"]["gid"].Value}");
            if(depots.Length==0)throw new IOException("No public Windows server version.");
            var chosen=depots.OrderByDescending(d=>d["manifests"]["preaquatica"]["size"].AsLong()).First();
            uint depot=uint.Parse(chosen.Name!);
            ulong gid=chosen["manifests"]["preaquatica"]["gid"].AsUnsignedLong();
            var authorization=await apps.GetDepotDecryptionKey(depot,serverApp).ToTask().WaitAsync(ct);
            if(authorization.Result!=EResult.OK)throw new IOException($"Server depot unavailable: {authorization.Result}");
            ulong code=await content.GetManifestRequestCode(depot,serverApp,gid,"preaquatica").WaitAsync(ct);
            if(code==0)throw new IOException("No authorized manifest code");
            var hosts=servers
                .Where(s=>s.Type is "SteamCache" or "CDN" && !s.UseAsProxy && s.Protocol==CDN.Server.ConnectionProtocol.HTTPS &&
                    (s.AllowedAppIds==null||!s.AllowedAppIds.Any()||s.AllowedAppIds.Contains(serverApp)))
                .OrderBy(s=>s.WeightedLoad).Take(5).ToList();
            using var cdn=new CDN.Client(c);
            foreach(var host in hosts){
                try{
                    var manifest=await cdn.DownloadManifestAsync(depot,gid,code,host,authorization.DepotKey).WaitAsync(ct);
                    Assert(!manifest.FilenamesEncrypted&&manifest.ManifestGID==gid,"public server depot");
                    var small=manifest.Files!.Where(f=>f.FileName.EndsWith(".txt",StringComparison.OrdinalIgnoreCase)&&f.TotalSize is >0 and <=4096 && f.Chunks.Count==1)
                        .OrderBy(f=>f.FileName=="version.txt"?0:1).ThenBy(f=>f.TotalSize).First();
                    var chunk=small.Chunks.Single();
                    byte[] data=new byte[chunk.UncompressedLength];
                    int n=await cdn.DownloadDepotChunkAsync(depot,chunk,host,data,authorization.DepotKey).WaitAsync(ct);
                    Assert(n==data.Length&&data.Length==(int)small.TotalSize,"single official block length");
                    Assert(SHA1.HashData(data).SequenceEqual(chunk.ChunkID!)&&SHA1.HashData(data).SequenceEqual(small.FileHash!),"published SHA-1");
                    Console.WriteLine($"PASS HTTPS: public dedicated server · {manifest.Files!.Count} entries · {small.FileName} · {n} bytes · checksum OK");
                    return;
                }catch(SteamKitWebRequestException e){Console.WriteLine("HTTP "+e.StatusCode);}
                catch(System.Net.Http.HttpRequestException e){Console.WriteLine("Network "+e.StatusCode);}
            }
            throw new IOException("Public server CDN not available.");
        }finally{timeout.Cancel();c.Disconnect();await pump;}
    }
}
