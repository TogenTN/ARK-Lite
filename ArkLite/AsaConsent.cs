using ArkLite.Delta;
namespace ArkLite;

internal enum AsaMode { Off, Alert, Automatic }

// Only created by an explicitly persistent QR sign-in. No password, browser cookie,
// desktop client's files or token belonging to a normal download is ever imported.
internal sealed class AsaGrant
{
    public required ulong Owner {get;init;}
    public required string Account {get;init;}
    public required string Refresh {get;init;}
    internal void Check(ulong owner)
    {
        if(owner==0||owner!=Owner||string.IsNullOrWhiteSpace(Account)||Account.Length>128||
           Account.Any(char.IsControl)||string.IsNullOrWhiteSpace(Refresh)||Refresh.Length>32768||
           Refresh.Any(char.IsControl))throw new AsaAuthExpired();
    }
    public override string ToString()=>"Steam Guard";
}
internal sealed class AsaAuthExpired():IOException(L.S("Подтверди вход в Steam Guard заново. Сохранённый сеанс больше не действует."));
internal sealed record AsaConsent(Guid Key,string Root,Stamp Directory,ulong Owner,string Maps,
    AsaMode Mode,int? Prior,long Limit,bool Paused=false)
{
    internal sealed record History(uint Before,uint After,long Download,long Reused,long Time);
    public History? Last {get;init;}
    public AsaDeferred? Deferred {get;init;}
    internal const long GB=1_000_000_000L;
    internal static readonly long[] Caps=[0,5*GB,10*GB,25*GB,50*GB,100*GB];
    internal bool Enabled=>Mode!=AsaMode.Off;
    internal static string MapKey(AsaInstall game)=>string.Join(",",game.Depots.Select(d=>d.Id).Order());
    internal bool SameInstallation(AsaInstall game)=>game.Lib.IsAsa&&
        string.Equals(game.Lib.Root,Root,StringComparison.OrdinalIgnoreCase)&&DirectoryIndex.FolderIdentity(game.Root)==Directory;
    internal bool Bound(AsaInstall game,AsaSteamPolicy state)=>SameInstallation(game)&&state.Owner==Owner;
    internal bool Matches(AsaInstall game,AsaSteamPolicy state)=>Bound(game,state)&&Maps==MapKey(game)&&state.Behavior==AsaSteamPolicy.OnLaunch;
    internal void Check()
    {
        if(Key==Guid.Empty||string.IsNullOrEmpty(Root)||!Path.IsPathFullyQualified(Root)||Root.StartsWith(@"\\")||
           Directory==default||Owner==0||!Enum.IsDefined(Mode)||!Caps.Contains(Limit)||
           (Mode!=AsaMode.Automatic&&(Paused||Limit!=0||Deferred!=null))||Prior is not (null or 0 or 2 or 3)||
           (Deferred!=null&&(!Deferred.Valid||Paused))||
           string.IsNullOrEmpty(Maps)||Maps.Length>256||Maps.Any(c=>!char.IsAsciiDigit(c)&&c!=','))throw Unsafe();
    }
    internal static InvalidDataException Unsafe()=>new(L.S("Не удалось прочитать настройки автообновления. Сбрось их и настрой заново."));
    public override string ToString()=>Mode.ToString();
}

// The outer receipt protects the mode, consent and installation binding. The inner
// protected blob is opened only when an authorized update actually needs Steam.
internal sealed class AsaVault(string path)
{
    internal static AsaVault Default=>new(Path.Combine(LocalStore.Folder,"ascended-auto-v1.dat"));
    static readonly byte[] Purpose="ARK Lite / ASA / update consent v1"u8.ToArray();
    static byte[] TokenPurpose(Guid key)=>Encoding.ASCII.GetBytes("ARK Lite / Steam Guard / 2399830 / "+key.ToString("N"));
    sealed record Entry(int Format,AsaConsent Config,byte[]? Secret);
    static byte[] Protect<T>(T item,byte[] purpose)
    {
        var clear=JsonSerializer.SerializeToUtf8Bytes(item,LocalStore.Json);
        try{return ProtectedData.Protect(clear,purpose,DataProtectionScope.CurrentUser);}
        finally{CryptographicOperations.ZeroMemory(clear);}
    }
    static T Open<T>(byte[] data,byte[] purpose) where T:class
    {
        try{
            var raw=ProtectedData.Unprotect(data,purpose,DataProtectionScope.CurrentUser);
            try{return JsonSerializer.Deserialize<T>(raw,LocalStore.Json)??throw AsaConsent.Unsafe();}
            finally{CryptographicOperations.ZeroMemory(raw);}
        }catch(Exception ex)when(ex is CryptographicException or JsonException or NotSupportedException){
            throw AsaConsent.Unsafe();
        }
    }
    internal bool Exists{
        get{PathRules.CheckNoLinks(path);if(Directory.Exists(path))throw AsaConsent.Unsafe();return File.Exists(path);}
    }
    Entry? Read()
    {
        if(!Exists)return null;
        using var f=PatchStore.At(path,readOnly:true);
        if(f.Length is <32 or >131072)throw AsaConsent.Unsafe();
        var data=new byte[f.Length];f.ReadExactly(data);
        var row=Open<Entry>(data,Purpose);
        if(row.Format!=1||row.Config==null||(row.Secret!=null)!=(row.Config.Mode==AsaMode.Automatic))throw AsaConsent.Unsafe();
        row.Config.Check();return row;
    }
    internal AsaConsent? Load()=>Read()?.Config;
    internal AsaGrant Unlock(AsaConsent scope)
    {
        var entry=Read();
        if(entry==null||entry.Config!=scope||scope.Mode!=AsaMode.Automatic||scope.Paused||entry.Secret==null)throw AsaSteamPolicy.Changed();
        var secret=Open<AsaGrant>(entry.Secret,TokenPurpose(scope.Key));
        secret.Check(scope.Owner);return secret;
    }
    void Write(AsaConsent config,byte[]? secret,AsaConsent? expected)
    {
        config.Check();
        if((secret!=null)!=(config.Mode==AsaMode.Automatic))throw AsaConsent.Unsafe();
        var bytes=Protect(new Entry(1,config,secret),Purpose);
        if(bytes.Length>131072||Load()!=expected)throw AsaSteamPolicy.Changed();
        PathRules.CheckNoLinks(path);
        string folder=Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(folder);PathRules.CheckNoLinks(folder);
        string temp=Path.Combine(folder,"asa-consent-"+Guid.NewGuid().ToString("N")+".tmp");
        Stamp? staged=null;
        try{
            using(var stream=PatchStore.At(temp,create:true)){
                staged=PatchStore.Identity(stream,temp);stream.Write(bytes);stream.Flush(true);
            }
            if(Load()!=expected||PatchLedger.Hash(bytes)!=PatchLedger.Digest(temp))throw AsaSteamPolicy.Changed();
            File.Move(temp,path,expected!=null);
        }finally{
            if(staged!=null&&File.Exists(temp)){
                using(var file=PatchStore.At(temp,staged,readOnly:true)){}
                File.Delete(temp);
            }
        }
    }
    internal void Clear(AsaConsent? expected,bool damaged=false)
    {
        if(!Exists)return;
        if(damaged){
            try{_=Read();throw AsaSteamPolicy.Changed();}
            catch(InvalidDataException){}
        }else if(expected==null||Load()!=expected)throw AsaSteamPolicy.Changed();
        using(var file=PatchStore.At(path,readOnly:true)){}
        File.Delete(path);
    }
    internal void Enroll(AsaConsent config,AsaGrant? secret,AsaConsent? expected)
    {
        if(config.Mode==AsaMode.Automatic){
            if(secret==null)throw new AsaAuthExpired();
            secret.Check(config.Owner);
        }else if(secret!=null)throw AsaConsent.Unsafe();
        Write(config,secret==null?null:Protect(secret,TokenPurpose(config.Key)),expected);
    }
    internal AsaConsent Change(AsaConsent expected,bool? pause=null,long? limit=null,AsaConsent.History? completed=null,
        AsaDeferred? deferred=null)
    {
        var entry=Read();
        if(entry?.Config!=expected||expected.Mode!=AsaMode.Automatic)throw AsaSteamPolicy.Changed();
        var next=expected with{Paused=pause??expected.Paused,Limit=limit??expected.Limit,Last=completed??expected.Last,Deferred=deferred};
        Write(next,entry.Secret,expected);return next;
    }
    internal AsaConsent Forget(AsaConsent expected,bool keepAlerts)
    {
        var next=expected with{Key=Guid.NewGuid(),Mode=keepAlerts?AsaMode.Alert:AsaMode.Off,Limit=0,Paused=false,Deferred=null};
        if(!keepAlerts&&next.Prior==null)Clear(expected);
        else Write(next,null,expected);
        return next;
    }
}

// Tied to what the user saw at the confirmation screen, including the install
// directory identity. Recheck all of it after QR and before changing Steam.
internal sealed record AsaEnrollment(AsaInstall Game,AsaSteamPolicy Steam,AsaConsent? Previous,AsaConsent Target)
{
    internal static AsaEnrollment Plan(AsaInstall game,AsaVault vault,AsaMode mode,long limit,Action quiet)
    {
        if(mode is not (AsaMode.Alert or AsaMode.Automatic))throw AsaConsent.Unsafe();
        var state=AsaSteamPolicy.RequireIdle(game,quiet);
        var old=vault.Load();
        if(old!=null&&!old.Bound(game,state))throw AsaSteamPolicy.Changed();
        AsaCatalog.Pick(game.Depots.Select(d=>d.Id)).Validate();
        int? prior=state.Behavior==AsaSteamPolicy.OnLaunch?old?.Prior:state.Behavior;
        var next=new AsaConsent(Guid.NewGuid(),game.Lib.Root,DirectoryIndex.FolderIdentity(game.Root),state.Owner,
            AsaConsent.MapKey(game),mode,prior,limit){Last=old?.Last};
        next.Check();
        return new(game,state,old,next);
    }
    internal void Apply(AsaVault vault,AsaGrant? secret,Action quiet)
    {
        if((secret!=null)!=(Target.Mode==AsaMode.Automatic))throw AsaConsent.Unsafe();
        secret?.Check(Target.Owner);
        if(AsaSteamPolicy.RequireIdle(Game,quiet)!=Steam||vault.Load()!=Previous||!Target.Bound(Game,Steam))
            throw AsaSteamPolicy.Changed();
        if(Steam.Behavior==AsaSteamPolicy.OnLaunch){
            vault.Enroll(Target,secret,Previous);return;
        }
        // A stop between these two independent files can only leave a disabled
        // mode and a restore option. Never activate before Steam was rechecked.
        var dormant=Target with{Mode=AsaMode.Off,Limit=0};
        vault.Enroll(dormant,null,Previous);
        var updated=Steam.Set(Game,AsaSteamPolicy.OnLaunch,quiet);
        if(AsaSteamPolicy.RequireIdle(Game,quiet)!=updated||!Target.Matches(Game,updated))throw AsaSteamPolicy.Changed();
        vault.Enroll(Target,secret,dormant);
    }
    internal static bool Restore(AsaInstall game,AsaVault vault,AsaConsent disabled,Action quiet)
    {
        if(disabled.Enabled||disabled.Prior==null||vault.Load()!=disabled)throw AsaSteamPolicy.Changed();
        var current=AsaSteamPolicy.RequireIdle(game,quiet);
        if(!disabled.Bound(game,current))throw AsaSteamPolicy.Changed();
        // Preserve the user's newer choice if changed outside ARK Lite.
        bool change=current.Behavior==AsaSteamPolicy.OnLaunch;
        if(change)current.Set(game,disabled.Prior.Value,quiet);
        vault.Clear(disabled);return change;
    }
}
