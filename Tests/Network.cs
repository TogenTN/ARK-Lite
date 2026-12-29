using ArkLite;
internal static partial class Program
{
    static async Task CheckHandshake()
    {
        // No account names, cookies or credentials. Drop the short-lived challenge immediately without displaying it.
        using var cancel=new CancellationTokenSource(TimeSpan.FromSeconds(80));
        await using var s=new SteamSession();
        bool challenge=false;
        try{
            await s.ConnectAsync(value=>{
                if(string.IsNullOrWhiteSpace(value))return;
                var bytes=QRCoder.PngByteQRCodeHelper.GetQRCode(value,QRCoder.QRCodeGenerator.ECCLevel.M,8);
                challenge=bytes.Length>200;
                System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes);
                cancel.Cancel();
            },cancel.Token);
        }catch(OperationCanceledException)when(challenge){}
        if(!challenge||s.Owner!=0)throw new Exception("Challenge smoke test failed");
        Console.WriteLine("PASS: Steam QR challenge generated in memory, not displayed. Cancelled before account approval.");
    }
    static async Task CheckPublic()
    {
        using var cancel=new CancellationTokenSource(TimeSpan.FromSeconds(110));
        await using var s=new SteamSession();
        await s.PublicInfoAsync(cancel.Token,includeServers:true);
        Console.WriteLine($"Public metadata only. TLS Steam CDN choices: {s.ServerCount}");
        foreach(Branch b in Enum.GetValues<Branch>()){
            var sel=new Selection(b,PackMode.Max,Catalog.Packs.Where(x=>x.Supports(b)).Select(x=>x.Depot).ToArray());
            var rel=await s.ReleaseAsync(sel,cancel.Token);
            Console.WriteLine($"{b} {rel.Build} {rel.Depots.Length}");
            foreach(var d in rel.Depots)Console.WriteLine($"{d.Pack.Title} {d.Pack.Depot} {d.Gid} {d.Size} {d.Network}");
        }
    }
}
