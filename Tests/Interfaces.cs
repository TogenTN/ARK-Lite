using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Buffers.Binary;
using ArkLite;
internal static partial class Program
{
    static async Task NetworkSample()
    {
        using var max=new CancellationTokenSource(12000);CancellationToken ct=max.Token;
        using var socket=new UdpClient(new IPEndPoint(IPAddress.Loopback,0));
        int port=((IPEndPoint)socket.Client.LocalEndPoint!).Port;
        var fake=Task.Run(async()=>{
            for(int i=0;i<2;i++){
                var q=await socket.ReceiveAsync(ct);
                Assert(q.Buffer[4]==(i==0?0x54:0x55),"query request");
                await socket.SendAsync(new byte[]{255,255,255,255,0x41,8,7,6,5},q.RemoteEndPoint,ct);
                var confirm=await socket.ReceiveAsync(ct);
                Assert(confirm.Buffer[^4..].SequenceEqual(new byte[]{8,7,6,5}),"challenge");
                using var data=new MemoryStream();using var w=new BinaryWriter(data);
                void Field(string s){w.Write(Encoding.UTF8.GetBytes(s));w.Write((byte)0);}
                w.Write(-1);
                if(i==0){
                    w.Write((byte)0x49);w.Write((byte)17);Field("Sample");Field("TheIsland");Field("ark_survival_evolved");Field("ARK: Survival Evolved");
                    w.Write(unchecked((ushort)Catalog.App));w.Write(new byte[]{1,10,0,100,119,1,0});Field("358.25");
                }else{
                    w.Write((byte)0x44);w.Write((byte)1);w.Write((byte)0);Field("Игрок 1");w.Write(5);w.Write(4.5f);
                }
                await socket.SendAsync(data.ToArray(),q.RemoteEndPoint,ct);
            }
        });
        var reply=await ServerQuery.One("127.0.0.1",port,true,ct);await fake;
        Assert(reply.People.Single()=="Игрок 1"&&reply.Map=="TheIsland"&&reply.Locked&&reply.Online==1&&reply.Slots==10&&reply.Version=="358.25","A2S details");
        Assert(Listing.Steam("ark.example.org",27016)=="steam://connect/ark.example.org:27016"&&Listing.ConsoleJoin("192.168.1.10",7779)=="open 192.168.1.10:7779","launch strings");
        Rejected(()=>Listing.Steam("host:8080/",333),"strict join");
        Rejected(()=>ConsoleRcon.Allowed("DoExit"),"no manual exit");
        Rejected(()=>ConsoleRcon.Allowed("Broadcast hi;DoExit"),"chained commands");
        Assert(ConsoleRcon.Allowed("ListPlayers")=="ListPlayers","console allowlist");
        using var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
        port=((IPEndPoint)listener.LocalEndpoint).Port;
        Assert(ConsoleRcon.OwnsPort(port,Environment.ProcessId)&&!ConsoleRcon.OwnsPort(port,0),"owner by PID");
        var srv=Task.Run(async()=>{
            using var client=await listener.AcceptTcpClientAsync(ct);var stream=client.GetStream();
            for(int i=0;i<2;i++){
                byte[] length=new byte[4];await stream.ReadExactlyAsync(length,ct);
                var b=new byte[BitConverter.ToInt32(length)];await stream.ReadExactlyAsync(b,ct);
                Assert(Encoding.UTF8.GetString(b,8,b.Length-10)==(i==0?"fixture":"ListPlayers"),"rcon request");
                byte[] content=Encoding.UTF8.GetBytes(i==0?"":"Игрок 1\nToken=hidden\n");
                byte[] p=new byte[14+content.Length];
                BinaryPrimitives.WriteInt32LittleEndian(p,content.Length+10);
                BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(4),101+i);
                BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(8),i==0?2:0);content.CopyTo(p,12);
                await stream.WriteAsync(p.AsMemory(0,3),ct);await stream.WriteAsync(p.AsMemory(3),ct);
            }
        });
        using(var client=new TcpClient()){await client.ConnectAsync(IPAddress.Loopback,port,ct);
            string s=await ConsoleRcon.Exchange(client.GetStream(),"fixture","ListPlayers",ct);await srv;
            Assert(s.Contains("Игрок 1")&&!s.Contains("hidden"),"RCON authenticated and filtered");}
        Console.WriteLine("PASS "+checks+" loopback protocol and client checks.");
    }
    static void ToolsSuite(string root)
    {
        string path=Fixture(root);var lib=new Library(path);
        string g=Path.Combine(lib.Apps,"common","Light Fixture"),asset=Path.Combine(g,"Content","data.pak");
        Directory.CreateDirectory(Path.GetDirectoryName(asset)!);
        var bytes=new byte[3<<20];new Random(7).NextBytes(bytes.AsSpan(0,32768));File.WriteAllBytes(asset,bytes);
        Directory.CreateDirectory(Path.Combine(g,"Saves"));File.WriteAllBytes(Path.Combine(g,"Saves","save.pak"),new byte[1<<17]);
        string manifest=Path.Combine(lib.Apps,"appmanifest_45678.acf");
        File.WriteAllText(manifest,"\"AppState\" { \"appid\" \"45678\" \"installdir\" \"Light Fixture\" \"name\" \"Light Fixture\" \"buildid\" \"17\" \"StateFlags\" \"4\" \"SizeOnDisk\" \"3145728\" }");
        var a=OtherGames.Find([lib]).Single();
        using var job=new Job(_=>{});
        var inventory=OtherGames.Inspect(a,job);
        Assert(inventory.Files.Count==1&&inventory.Bytes==bytes.Length&&inventory.Owned==0,"only assets");
        string rel=inventory.Files.Single().Relative;
        using(var j=new Journal(a.Log)){
            var x=SingleFile.Apply(asset,rel,PackMode.Smart,false,j,null,new(1,1),4096,job.Token,libraryAsset:true);
            Assert(x.Result==PackMode.Max&&x.Changed,"large asset chosen LZX");
        }
        var after=OtherGames.Inspect(a,job);
        Assert(after.Owned==1&&after.Saved>0,"separate ownership");
        using(var j=new Journal(a.Log)){
            var x=SingleFile.Apply(asset,rel,PackMode.Fast,true,j,after.Files.Single().Owner,new(1,1),4096,job.Token,libraryAsset:true);
            Assert(x.Changed&&File.ReadAllBytes(asset).SequenceEqual(bytes),"asset rollback");
        }
        var dir=Workshop.InstalledFolder(lib.Game);
        Directory.CreateDirectory(Path.Combine(dir,"1234"));File.WriteAllBytes(Path.Combine(dir,"1234.mod"),new byte[53]);
        File.WriteAllBytes(Path.Combine(dir,"1234","sample"),new byte[100]);
        string ws=Path.Combine(lib.Apps,"workshop");Directory.CreateDirectory(ws);
        File.WriteAllText(Path.Combine(ws,"appworkshop_346110.acf"),"\"AppWorkshop\" { \"WorkshopItemsInstalled\" { \"1234\" { \"timeupdated\" \"90\" } } }");
        var mods=Workshop.Scan([lib],lib.Game,job);
        Assert(mods.Length==1&&mods[0].Ready&&mods[0].Total==153&&mods[0].Stamp==90,"workshop local totals");
        var online=new Dictionary<ulong,PublicMod>{{1234,new(1234,"Title",Catalog.App,120,900,[66],false,true)},{501,new(501,"Other",22,120,500,[],false,true)}};
        var report=ModCheck.Compare([1234,501,345],mods,online);
        Assert(report.Wrong.Single()==501&&report.Outdated.Single()==1234&&report.Needs.Single()==66&&report.Unavailable.Single()==345,"missing dependency, other app and update");
        var save=new ServerPlan(Together.Create(),"SavedArks",10,27020,false,new(),[],true);
        Rejected(()=>GameSettings.Security(lib.Game,"","",true,27020),"no RCON without password");
        Assert(!save.Arguments().Any(a=>a.Contains("assword")),"no secret in process args");
        EndFixture(root,path);
        Console.WriteLine("PASS "+checks+" local Workshop, asset compression, server security checks.");
    }
}
