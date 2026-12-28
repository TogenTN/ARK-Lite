using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Diagnostics;
using System.Text;
using ArkLite;

internal static partial class Program
{
    sealed class FriendClock:TimeProvider
    {
        long ms;
        public override long TimestampFrequency=>1000;
        public override long GetTimestamp()=>ms;
        public override DateTimeOffset GetUtcNow()=>DateTimeOffset.FromUnixTimeSeconds(1800000000).AddMilliseconds(ms);
        internal void Step(long by)=>ms+=by;
    }
    sealed class FriendLine(string host):IFriendWire
    {
        public FriendLink Link{get;}=new(IPAddress.Parse(host),24,0);
        internal FriendLine? Peer;
        internal bool Block;
        internal readonly Queue<(IPAddress From,byte[] Payload)> Inbox=new();
        internal int Sent;
        internal bool Closed;
        public void Send(IPAddress to,byte[] message)
        {
            if(Closed||!Link.Allows(to)||Peer==null||!Peer.Link.Address.Equals(to))throw new Exception("unexpected target");
            Sent++;
            if(!Block&&!Peer.Closed)Peer.Inbox.Enqueue((Link.Address,message));
        }
        public void Drain(Action<IPAddress,ReadOnlyMemory<byte>> receive)
        {
            while(Inbox.TryDequeue(out var m))receive(m.From,m.Payload);
        }
        public void Dispose(){Closed=true;Inbox.Clear();}
    }
    static void Friends22(string root)
    {
        string folder=Fixture(root);
        try{
            var clock=new FriendClock();
            var a=new FriendLine("192.0.2.17");var b=new FriendLine("192.0.2.43");
            a.Peer=b;b.Peer=a;
            var addr=a.Link.Address;
            var other=b.Link.Address;
            Assert(!ContactBook.Empty.Enabled&&!ContactBook.Empty.ShareWorld,"private defaults");
            Assert(a.Link.Allows(other)&&!a.Link.Allows(addr)&&!a.Link.Allows(IPAddress.Parse("192.0.2.0"))&&
                !a.Link.Allows(IPAddress.Parse("192.0.2.255"))&&!a.Link.Allows(IPAddress.Parse("198.51.100.7"))&&
                !a.Link.Allows(IPAddress.IPv6Loopback),"only unicast peers in this subnet");
            var code=FriendCode.Create(addr);string raw=code.Encode();
            var parsed=FriendCode.Parse("  "+raw+" ");
            Assert(raw.Length==34&&raw.StartsWith("AF2-")&&parsed.Token.SequenceEqual(code.Token)&&parsed.Address.Equals(addr),"code format");
            Assert(FriendCode.Create(addr).Encode()!=raw,"unique per issue");
            Rejected(()=>FriendCode.Parse(raw.Substring(0,33)+(raw[^1]=='A'?"B":"A")),"mistyped");
            Rejected(()=>FriendCode.Parse("ARK1/foo"),"server invite is not a contact");
            Rejected(()=>FriendCode.Parse(raw+"="),"noncanonical");
            Rejected(()=>ContactBook.Nickname(""),"empty");
            Rejected(()=>ContactBook.Nickname(new string('a',25)),"long");
            Rejected(()=>ContactBook.Nickname("Nick\nname"),"unsafe name");
            Assert(ContactBook.Nickname(" Ліс_2 ")=="Ліс_2"&&ContactBook.Nickname("青岛")=="青岛","multilingual");
            var k=RandomNumberGenerator.GetBytes(32);
            var k2=RandomNumberGenerator.GetBytes(32);
            var owner=new ContactBook("LocalFriend",true,false,[]);
            var entry=new Contact(other.ToString(),"PrivateName",k,1799800000);
            Rejected(()=>(owner with{List=[entry,entry]}).Validate(),"duplicates");
            Rejected(()=>owner.Put(entry with{Key=[]}),"invalid key size");
            Rejected(()=>owner.Put(entry with{Host="not-ip"}),"IP address only");
            Rejected(()=>owner.Put(entry with{SeenUtc=long.MaxValue}),"invalid date");
            var full=owner with{List=Enumerable.Range(1,ContactBook.Capacity).Select(i=>entry with{Host="192.0.2."+i}).ToArray()};
            Rejected(()=>full.Put(entry with{Host="192.0.2.100"}),"enforce capacity");
            Assert(full.Put(entry with{Nick="Replacement"}).List.Length==ContactBook.Capacity,"allow confirmed re-pair");
            string file=Path.Combine(folder,"friends-v1.dat");
            var vault=new ContactVault(file);
            Assert(!vault.Load().Enabled&&!File.Exists(file),"no writes before activation");
            vault.Save(owner.Put(entry));
            var book=vault.Load();
            Assert(book.Nick==owner.Nick&&book.List.Single().Key.SequenceEqual(k)&&book.List[0].SeenUtc==entry.SeenUtc,"DPAPI round trip");
            byte[] blob=File.ReadAllBytes(file);
            Assert(blob.AsSpan().IndexOf("PrivateName"u8)<0&&blob.AsSpan().IndexOf(Encoding.UTF8.GetBytes(Convert.ToBase64String(k)))<0,"no clear name or key");
            blob[^1]^=1;File.WriteAllBytes(file,blob);
            bool failed=false;try{vault.Load();}catch(Exception ex)when(ex is CryptographicException or InvalidDataException){failed=true;}
            Assert(failed&&File.ReadAllBytes(file).SequenceEqual(blob),"unreadable vault never overwritten");
            File.WriteAllBytes(file,new byte[131073]);
            Rejected(()=>vault.Load(),"oversize contact store");
            FriendFrame status=new(Guid.NewGuid(),"Raptor",Status:new(Mood.Playing));
            var wire=FriendPackets.Seal(addr,other,FriendAction.Question,status,k);
            Assert(FriendPackets.Inspect(wire,addr,other,out var kind)&&kind==FriendAction.Question&&
                FriendPackets.Read(wire,kind,k)==status,"packet round trip");
            Assert(!FriendPackets.Inspect(wire,other,addr,out _)&&!FriendPackets.Inspect([],addr,other,out _)&&
                !FriendPackets.Inspect(new byte[1025],addr,other,out _),"route and size constraints");
            Assert(FriendPackets.Read(wire,kind,k2)==null&&wire.AsSpan().IndexOf("Raptor"u8)<0,"separate contact keys");
            wire[^1]^=1;
            Assert(FriendPackets.Read(wire,kind,k)==null,"damaged datagram ignored");
            Assert(!new FriendStatus(Mood.Hosting,new("bad",7777,27015)).Allowed&&
                !new FriendStatus(Mood.Hosting,new("TheIsland",7777,7778)).Allowed&&
                !new FriendStatus(Mood.Here,new("TheIsland",7777,27015)).Allowed&&
                !new FriendStatus(Mood.Away).Allowed,"bounded statuses");
            Rejected(()=>FriendPackets.Seal(addr,other,FriendAction.Answer,new(Guid.Empty),k),"empty frame");
            ContactBook diskA=ContactBook.Empty,diskB=ContactBook.Empty;
            bool locked=false;
            using var left=new ContactService(diskA,v=>{if(locked)throw new IOException("synthetic");diskA=v;},clock);
            using var right=new ContactService(diskB,v=>diskB=v,clock);
            void Exchange(int count=4){for(int i=0;i<count;i++){left.Tick();right.Tick();}}
            Rejected(left.Issue,"disabled");
            left.Configure("Nova",true,false);right.Configure("Spark",true,false);
            Rejected(left.Issue,"adapter required");
            left.Attach(a);right.Attach(b);
            Exchange();Assert(a.Sent+b.Sent==0,"idle with no contacts sends nothing");
            left.Issue();string first=left.Code!;
            Assert(left.SecondsLeft==600&&first!=raw,"ten minute issue");
            Rejected(()=>left.Request(first),"self");
            Rejected(()=>right.Request(FriendCode.Create(IPAddress.Parse("198.51.100.4")).Encode()),"out of subnet");
            left.Revoke();right.Request(first);Exchange();
            Assert(left.Incoming==null&&right.Note==SocialNote.Pending,"revocation");
            right.Cancel();Exchange();left.Issue();var old=left.Code!;
            clock.Step(600000);Exchange();Assert(left.Code==null&&left.Note==SocialNote.Expired,"expired code");
            left.Issue();right.Request(old);Exchange();Assert(left.Incoming==null,"old code after renewal");
            right.Cancel();Exchange();right.Request(left.Code!);Exchange();
            Assert(left.Incoming?.Nick=="Spark"&&left.Code==null&&right.Note==SocialNote.Delivered,"receipt");
            Assert(diskA.List.Length==0&&diskB.List.Length==0&&left.Views().Length==0,"no add without approval");
            Rejected(left.Issue,"only one pending");
            right.Cancel();Exchange();
            Assert(left.Incoming==null&&left.Note==SocialNote.Cancelled&&right.Outgoing==null,"cancel both");
            left.Issue();right.Request(left.Code!);Exchange();left.Respond(false);Exchange();
            Assert(left.Note==SocialNote.Declined&&right.Note==SocialNote.Declined&&right.Outgoing==null,"declined");
            left.Issue();right.Request(left.Code!);Exchange();clock.Step(600001);left.Respond(true);Exchange();
            Assert(left.Incoming==null&&right.Outgoing==null&&diskA.List.Length==0&&diskB.List.Length==0,"late confirmation");
            left.Issue();right.Request(left.Code!);Exchange();b.Block=true;right.Cancel();b.Block=false;
            clock.Step(36000);left.Respond(true);Exchange();
            Assert(left.Book.List.Length==0&&left.Incoming==null&&left.Note==SocialNote.Expired,"expired after lost cancel");
            left.Issue();right.Request(left.Code!);Exchange();a.Block=true;left.Respond(false);a.Block=false;
            clock.Step(36000);Exchange();Assert(right.Outgoing==null&&right.Note==SocialNote.Expired,"expired after lost decline");
            left.Issue();right.Request(left.Code!);Exchange();
            for(int i=0;i<30;i++){clock.Step(4800);Exchange();}
            Assert(left.Incoming!=null&&right.Note==SocialNote.Delivered,"long review kept alive by matching sender");
            left.Respond(false);Exchange();
            left.Issue();b.Block=true;right.Request(left.Code!);Exchange();
            Assert(left.Incoming==null,"packet lost");
            b.Block=false;clock.Step(4800);Exchange();Assert(left.Incoming!=null,"request retry");
            locked=true;Rejected(()=>left.Respond(true),"save failure propagated");locked=false;
            Assert(left.Incoming!=null&&left.Book.List.Length==0,"save failed before consent commit");
            left.Respond(true);Exchange();
            Assert(left.Note==SocialNote.Added&&right.Note==SocialNote.Added&&left.Code==null&&right.Outgoing==null,"approved");
            Assert(diskA.List.Single().Key.SequenceEqual(diskB.List.Single().Key)&&diskA.List[0].Key.Length==32,"durable matching keys");
            Assert(left.Views().Single().Mood==Mood.Here&&right.Views().Single().Mood==Mood.Here,"both online");
            Assert(left.Views()[0].Nick=="Spark"&&right.Views()[0].Nick=="Nova","aliases exchanged");
            left.Issue();Rejected(()=>right.Request(left.Code!),"avoid duplicate request");left.Revoke();
            right.Activity=new(Mood.Playing);clock.Step(11000);Exchange();
            Assert(left.Views()[0].Mood==Mood.Playing,"game running");
            var lobby=new LobbyStatus(true,"TheIsland","preaquatica","358.25",123,"731604991,1404697612",2);
            right.Activity=new(Mood.Playing,null,lobby);clock.Step(11000);Exchange();
            Assert(left.Views()[0].Lobby==lobby&&left.Views()[0].World==null,"opt-in lobby does not include server ports");
            right.Activity=FriendStatus.Default;clock.Step(11000);Exchange();
            Assert(left.Views()[0].Lobby==null,"lobby cleared");
            var map=new SharedMap("TheIsland",7779,27016);
            right.Activity=new(Mood.Hosting,map);clock.Step(11000);Exchange();
            Assert(left.Views()[0].World==null&&left.Views()[0].Mood==Mood.Here,"server sharing off");
            right.Configure("Sky",true,true);clock.Step(11000);Exchange();
            Assert(left.Views()[0].World==map&&left.Views()[0].Mood==Mood.Hosting&&left.Views()[0].Nick=="Sky","shared map and alias");
            right.Configure("Sky",true,false);clock.Step(11000);Exchange();
            Assert(left.Views()[0].World==null,"stop sharing");
            long seen=left.Views()[0].SeenUtc;left.Flush();right.Flush();
            Assert(seen>0&&diskA.List[0].SeenUtc==seen&&diskA.List[0].Nick=="Sky","last active persisted");
            b.Block=true;a.Block=true;clock.Step(36000);Exchange();
            Assert(left.Views()[0].Mood==Mood.Away&&right.Views()[0].Mood==Mood.Away&&left.Views()[0].SeenUtc==seen,"network interruption");
            b.Block=false;a.Block=false;clock.Step(11000);Exchange();
            Assert(left.Views()[0].Mood==Mood.Here&&right.Views()[0].Mood==Mood.Here,"reconnected");
            right.Configure("Sky",false,false);left.Tick();
            Assert(!right.Connected&&b.Closed&&!diskB.Enabled&&diskB.List.Length==1&&left.Views()[0].Mood==Mood.Away,"disable immediately and retain list");
            locked=true;Rejected(()=>left.Configure("Nova",false,false),"failed preference save reported");
            Assert(a.Closed&&!left.Connected&&!left.Book.Enabled&&left.Views()[0].Mood==Mood.Away,"visibility stops despite storage failure");
            locked=false;left.Flush();Assert(!diskA.Enabled,"retry disabled preference save");
            left.Configure("Nova",true,false);
            a=new("192.0.2.17");b=new("192.0.2.43");a.Peer=b;b.Peer=a;
            using(var restartedA=new ContactService(diskA,v=>diskA=v,clock))
            using(var restartedB=new ContactService(diskB,v=>diskB=v,clock)){
                restartedB.Configure("Sky",true,false);restartedA.Attach(a);restartedB.Attach(b);
                for(int i=0;i<4;i++){restartedA.Tick();restartedB.Tick();}
                Assert(restartedA.Views()[0].Mood==Mood.Here&&restartedB.Views()[0].Mood==Mood.Here,"restart without another code");
                restartedA.Remove(other.ToString());restartedB.Tick();
                Assert(diskA.List.Length==0&&restartedA.Views().Length==0&&restartedB.Views()[0].Mood==Mood.Away,"remove contact");
                int sent=a.Sent;clock.Step(20000);restartedB.Tick();restartedA.Tick();
                Assert(a.Sent==sent,"removed peer no status response");
            }
            LoopbackFriends();
            Console.WriteLine("PASS "+checks+" friend assertions including two live loopback UDP clients, consent, storage and privacy.");
        }finally{EndFixture(root,folder);}
    }
    static void LoopbackFriends()
    {
        var index=NetworkInterface.LoopbackInterfaceIndex;
        using var s=new FriendSocket(new(IPAddress.Loopback,8,index),0);
        using var t=new FriendSocket(new(IPAddress.Parse("127.0.0.2"),8,index),s.LocalPort);
        using var left=new ContactService(new("Loop A",true,false,[]),_=>{});
        using var right=new ContactService(new("Loop B",true,true,[]),_=>{});
        Assert(s.LocalPort==t.LocalPort&&s.LocalPort>0,"local IPv4 sockets");
        left.Attach(s);right.Attach(t);
        left.Activity=new(Mood.Playing);
        right.Activity=new(Mood.Hosting,new("TheIsland",7779,27016),new(true,"TheIsland","preaquatica","358.25",123,"731604991",1));
        left.Issue();right.Request(left.Code!);
        void Wait(Func<bool> done,string name){
            var sw=Stopwatch.StartNew();
            while(sw.ElapsedMilliseconds<3500&&!done()){left.Tick();right.Tick();Thread.Sleep(8);}
            Assert(done(),name);
        }
        Wait(()=>left.Incoming?.Nick=="Loop B"&&right.Note==SocialNote.Delivered,"loopback request + receipt");
        Assert(left.Views().Length==0&&right.Views().Length==0,"no presence before approval");
        left.Respond(true);
        Wait(()=>left.Views().FirstOrDefault()?.World?.Game==7779&&right.Views().FirstOrDefault()?.Mood==Mood.Playing,"live reciprocal presence and map");
        Assert(left.Views()[0].Lobby is {Ready:true,Mods:"731604991"},"live lobby received");
        right.Disconnect();
        Wait(()=>left.Views().First().Mood==Mood.Away,"live offline");
    }
}
