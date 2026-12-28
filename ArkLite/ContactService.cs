using System.Net;
namespace ArkLite;

internal sealed record IncomingFriend(IPAddress Address,string Nick,byte[] Key,Guid Id);
internal sealed record OutgoingFriend(FriendCode Code,byte[] Key,Guid Id,long Until);
internal sealed record ContactView(string Host,string Nick,Mood Mood,long SeenUtc,SharedMap? World,LobbyStatus? Lobby=null);
internal enum SocialNote { None, Pending, Delivered, Added, Declined, Expired, Cancelled, Removed }
internal sealed class ContactService:IDisposable
{
    internal const long InvitationLifetime=600000,Silence=35000;
    const long ProbeDelay=10000,RetryDelay=4500;
    sealed class Pulse
    {
        internal Guid Expected,TheirChallenge,Proof;
        internal long Next,Recent=-1,Replied=-1;
        internal FriendStatus Activity=FriendStatus.Default;
        internal long LastSeen;
    }
    readonly Dictionary<string,Pulse> pulses=new(StringComparer.Ordinal);
    readonly Action<ContactBook> commit;
    readonly TimeProvider clock;
    readonly long initial;
    long Now=>(long)clock.GetElapsedTime(initial).TotalMilliseconds;
    long Utc=>clock.GetUtcNow().ToUnixTimeSeconds();
    long lastFlush;
    bool dirty;
    long nextAttempt,lastReceipt=-1,lastDelivery=-1;
    IFriendWire? channel;
    FriendCode? invite;
    long validTo;
    internal FriendStatus Activity{get;set;}=FriendStatus.Default;
    internal bool Connected=>channel!=null;
    internal ContactBook Book{get;private set;}
    internal SocialNote Note{get;private set;}
    internal IncomingFriend? Incoming{get;private set;}
    internal OutgoingFriend? Outgoing{get;private set;}
    internal string? Code=>invite!=null&&Incoming==null&&Now<validTo?invite.Encode():null;
    internal int SecondsLeft=>(int)Math.Max(0,((Outgoing?.Until??validTo)-Now+999)/1000);
    internal long Revision{get;private set;}
    internal ContactService(ContactBook book,Action<ContactBook> save,TimeProvider? time=null)
    {
        Book=book.Validate();commit=save;clock=time??TimeProvider.System;initial=clock.GetTimestamp();
    }
    void Update(ContactBook changed)
    {
        var people=changed.List.Select(p=>pulses.TryGetValue(p.Host,out var state)&&state.LastSeen>p.SeenUtc?
            p with{SeenUtc=state.LastSeen}:p).ToArray();
        var next=(changed with{List=people}).Validate();
        commit(next);Book=next;dirty=false;lastFlush=Now;Revision++;
    }
    internal void Configure(string nick,bool enabled,bool share)
    {
        string name=ContactBook.Nickname(nick);
        if(!enabled){
            // Stop immediately even when the drive is full. A failed preference write is retried on close.
            Disconnect();
            Book=Book with{Enabled=false};dirty=true;Revision++;
        }
        Update(Book with{Nick=name,Enabled=enabled,ShareWorld=share});
        if(enabled)foreach(var pulse in pulses.Values)pulse.Next=0;
        if(!share&&Activity.Mode==Mood.Hosting)Activity=FriendStatus.Default;
    }
    internal void Attach(IFriendWire wire)
    {
        if(!Book.Enabled){wire.Dispose();throw new InvalidOperationException();}
        Disconnect();channel=wire;Note=SocialNote.None;Revision++;
    }
    internal void Disconnect()
    {
        if(channel==null)return;
        try{
            foreach(var p in Book.List)SendLeave(p);
            if(Outgoing!=null)Send(Outgoing.Code.Address,FriendAction.Cancelled,new(Outgoing.Id),Outgoing.Key);
        }catch(System.Net.Sockets.SocketException){}
        finally{
            channel.Dispose();channel=null;invite=null;Outgoing=null;Incoming=null;Note=SocialNote.None;
            Book=Book with{List=Book.List.Select(p=>pulses.TryGetValue(p.Host,out var state)&&state.LastSeen>p.SeenUtc?p with{SeenUtc=state.LastSeen}:p).ToArray()};
            pulses.Clear();Revision++;
        }
    }
    internal void Flush(){if(dirty)Update(Book);}
    public void Dispose(){Disconnect();Flush();}
    void RequireLink()
    {
        if(!Book.Enabled||channel==null)throw new InvalidDataException(L.S("Для друзей включи Radmin VPN."));
    }
    internal void Issue()
    {
        RequireLink();
        if(Incoming!=null||Outgoing!=null)throw new InvalidDataException(L.S("Сначала ответь на текущую заявку или отмени её."));
        invite=FriendCode.Create(channel!.Link.Address);validTo=Now+InvitationLifetime;lastReceipt=-1;
        Note=SocialNote.None;Revision++;
    }
    internal void Revoke()
    {
        if(Incoming!=null){Respond(false);return;}
        invite=null;validTo=0;Note=SocialNote.None;Revision++;
    }
    internal void Request(string raw)
    {
        var code=FriendCode.Parse(raw);RequireLink();
        if(code.Address.Equals(channel!.Link.Address))throw new InvalidDataException(L.S("Это твой адрес. Вставь код друга."));
        if(!channel.Link.Allows(code.Address))throw new InvalidDataException(L.S("Адрес друга вне твоей сети Radmin VPN."));
        if(Incoming!=null||Outgoing!=null)throw new InvalidDataException(L.S("Сначала ответь на текущую заявку или отмени её."));
        if(Book.List.Any(p=>p.Host==code.Address.ToString()))throw new InvalidDataException(L.S("Этот друг уже в списке. Для новой связи удали старый контакт."));
        if(Book.List.Length>=ContactBook.Capacity)throw new InvalidDataException(L.S("Список друзей заполнен. Удали старый контакт."));
        invite=null;validTo=0;
        Outgoing=new(code,RandomNumberGenerator.GetBytes(32),Guid.NewGuid(),Now+InvitationLifetime);
        Note=SocialNote.Pending;nextAttempt=0;lastDelivery=-1;Revision++;SendRequest();
    }
    void SendRequest()
    {
        if(Outgoing is not {} outbox)return;
        Send(outbox.Code.Address,FriendAction.Offer,new(outbox.Id,Book.Nick,outbox.Key),outbox.Code.Token);
        nextAttempt=Now+RetryDelay;
    }
    internal void Cancel()
    {
        if(Outgoing is not {} pending)return;
        Send(pending.Code.Address,FriendAction.Cancelled,new(pending.Id),pending.Key);
        Note=SocialNote.Cancelled;Outgoing=null;Revision++;
    }
    internal void Respond(bool accept)
    {
        RequireLink();Expire();
        if(Incoming is not {} item)return;
        if(accept){
            var person=new Contact(item.Address.ToString(),item.Nick,item.Key);
            Update(Book.Put(person));pulses.Remove(person.Host);
            Note=SocialNote.Added;
        }else{
            Send(item.Address,FriendAction.Declined,new(item.Id),item.Key);
            Note=SocialNote.Declined;
        }
        Incoming=null;invite=null;validTo=0;Revision++;
        if(accept)Ask(Book.List[0]);
    }
    internal void Remove(string host)
    {
        var found=Book.List.SingleOrDefault(p=>p.Host==host);
        if(found==null)return;
        Update(Book with{List=Book.List.Where(p=>p.Host!=host).ToArray()});
        Note=SocialNote.Removed;
        try{SendLeave(found);}finally{pulses.Remove(host);Revision++;}
    }
    void SendLeave(Contact contact)
    {
        if(pulses.TryGetValue(contact.Host,out var pulse)&&pulse.TheirChallenge!=Guid.Empty)
            Send(IPAddress.Parse(contact.Host),FriendAction.Left,new(pulse.TheirChallenge),contact.Key);
    }
    internal ContactView[] Views()
    {
        long now=Now;
        return Book.List.Select(p=>{
            pulses.TryGetValue(p.Host,out var pulse);
            var online=Connected&&pulse!=null&&pulse.Recent>=0&&now-pulse.Recent<Silence;
            return new ContactView(p.Host,p.Nick,online?pulse!.Activity.Mode:Mood.Away,
                Math.Max(p.SeenUtc,pulse?.LastSeen??0),online?pulse!.Activity.World:null,online?pulse!.Activity.Lobby:null);
        }).OrderByDescending(p=>p.Mood!=Mood.Away).ThenBy(p=>p.Nick,StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
    void Send(IPAddress who,FriendAction action,FriendFrame frame,byte[] key)
    {
        if(channel==null||!channel.Link.Allows(who))return;
        channel.Send(who,FriendPackets.Seal(channel.Link.Address,who,action,frame,key));
    }
    Pulse Get(string host)
    {
        if(!pulses.TryGetValue(host,out var p))pulses[host]=p=new();
        return p;
    }
    FriendStatus Published=>Activity.Mode==Mood.Hosting&&!Book.ShareWorld?FriendStatus.Default:Activity;
    void Ask(Contact person)
    {
        var state=Get(person.Host);state.Expected=Guid.NewGuid();state.Next=Now+ProbeDelay;
        Send(IPAddress.Parse(person.Host),FriendAction.Question,new(state.Expected,Book.Nick,Status:Published with{Lobby=null}),person.Key);
    }
    void Expire()
    {
        long now=Now;
        // Retries double as keepalives. Do not approve a long-abandoned request if the
        // last cancellation message was lost. Only live requests may be accepted.
        if(invite!=null&&(now>=validTo||Incoming!=null&&lastReceipt>=0&&now-lastReceipt>=Silence)){
            invite=null;Incoming=null;Note=SocialNote.Expired;Revision++;
        }
        if(Outgoing!=null&&(now>=Outgoing.Until||lastDelivery>=0&&now-lastDelivery>=Silence)){Outgoing=null;Note=SocialNote.Expired;Revision++;}
        foreach(var state in pulses.Values)
            if(state.Recent>=0&&now-state.Recent>=Silence){state.Recent=-1;state.Proof=Guid.Empty;Revision++;}
    }
    internal void Tick()
    {
        if(!Book.Enabled||channel==null)return;
        Expire();
        channel.Drain(OnPacket);
        if(Outgoing!=null&&Now>=nextAttempt)SendRequest();
        foreach(var item in Book.List)if(Get(item.Host).Next<=Now)Ask(item);
        if(dirty&&Now-lastFlush>=180000)Flush();
    }
    void OnPacket(IPAddress from,ReadOnlyMemory<byte> buffer)
    {
        var data=buffer.Span;
        if(channel==null||!channel.Link.Allows(from)||!FriendPackets.Inspect(data,from,channel.Link.Address,out var kind))return;
        var host=from.ToString();long now=Now;
        if(kind==FriendAction.Offer){
            if(invite==null||now>=validTo||Incoming!=null&&!Incoming.Address.Equals(from)||lastReceipt>=0&&now-lastReceipt<1000)return;
            var msg=FriendPackets.Read(data,kind,invite.Token);
            if(msg==null||Incoming!=null&&Incoming.Id!=msg.Id)return;
            if(Incoming==null){Incoming=new(from,msg.Nick!,msg.Secret!,msg.Id);Revision++;}
            Send(from,FriendAction.Waiting,new(msg.Id),Incoming.Key);
            lastReceipt=now;return;
        }
        if(kind==FriendAction.Cancelled){
            if(Incoming is {} offer&&offer.Address.Equals(from)&&FriendPackets.Read(data,kind,offer.Key)?.Id==offer.Id){
                Incoming=null;invite=null;validTo=0;Note=SocialNote.Cancelled;Revision++;
            }
            return;
        }
        var person=Book.List.SingleOrDefault(p=>p.Host==host);
        FriendFrame? packet;
        if(Outgoing is {} request&&request.Code.Address.Equals(from)&&now<request.Until){
            packet=FriendPackets.Read(data,kind,request.Key);
            if(packet==null)return;
            if(kind==FriendAction.Declined&&packet.Id==request.Id){Outgoing=null;Note=SocialNote.Declined;Revision++;return;}
            if(kind==FriendAction.Waiting&&packet.Id==request.Id){
                lastDelivery=now;
                if(Note!=SocialNote.Delivered){Note=SocialNote.Delivered;Revision++;}
                return;
            }
            // The inviter only starts the mutual presence exchange after accepting.
            if(kind!=FriendAction.Question)return;
            person=new(host,packet.Nick!,request.Key);Update(Book.Put(person));
            Outgoing=null;Note=SocialNote.Added;Revision++;
        }else{
            if(person==null||kind is not (FriendAction.Question or FriendAction.Answer or FriendAction.Left))return;
            packet=FriendPackets.Read(data,kind,person.Key);
            if(packet==null)return;
        }
        var pulse=Get(host);
        if(kind==FriendAction.Question){
            if(pulse.Replied>=0&&now-pulse.Replied<500)return;
            pulse.Replied=now;pulse.TheirChallenge=packet.Id;
            // 2.3 rejects unknown JSON members. It accepts only the plain reply.
            // New peers accept the first response for their outstanding challenge.
            var advertised=Published;
            Send(from,FriendAction.Answer,new(packet.Id,Book.Nick,Status:advertised),person.Key);
            if(advertised.Lobby!=null)Send(from,FriendAction.Answer,new(packet.Id,Book.Nick,Status:advertised with{Lobby=null}),person.Key);
            if(pulse.Recent<0&&pulse.Expected==Guid.Empty)pulse.Next=0;
        }else if(kind==FriendAction.Answer&&packet.Id==pulse.Expected&&now<=pulse.Next){
            pulse.Expected=Guid.Empty;pulse.Proof=packet.Id;
            if(pulse.Recent<0||pulse.Activity!=packet.Status||person.Nick!=packet.Nick)Revision++;
            pulse.Recent=now;pulse.Activity=packet.Status!;pulse.LastSeen=Utc;dirty=true;
            if(person.Nick!=packet.Nick)Book=Book with{List=Book.List.Select(p=>p.Host==host?p with{Nick=packet.Nick!}:p).ToArray()};
        }else if(kind==FriendAction.Left&&pulse.Proof==packet.Id){
            pulse.Recent=-1;pulse.Proof=Guid.Empty;pulse.Expected=Guid.Empty;Revision++;
        }
    }
}
