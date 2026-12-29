using System.Text.RegularExpressions;
using ArkLite.Delta;
using SteamKit2;

namespace ArkLite;

// This field belongs to the desktop client. Never change the global defaults,
// the auto-update schedule or a file that belongs to another installation.
internal sealed record AsaSteamPolicy(ulong Owner,int Behavior,string Digest,Stamp File)
{
    internal const int OnLaunch=1;
    static readonly Regex Row=new(@"(?im)^[ \t]*""AutoUpdateBehavior""[ \t]+""([0-3])""[ \t]*\r?$",
        RegexOptions.CultureInvariant,TimeSpan.FromSeconds(2));
    static readonly UTF8Encoding Utf8=new(false,true);
    internal static IOException Changed()=>new(L.S("Настройки Steam изменились. Открой автообновление заново."));
    static (AsaSteamPolicy Policy,byte[] Bytes,int Offset) Read(AsaInstall game)
    {
        Library lib=game.Lib;
        if(!lib.IsAsa||game.Build==0||!game.Present)throw Changed();
        using var stream=PatchStore.At(lib.Acf,readOnly:true);
        if(stream.Length is <10 or >8*1024*1024)throw Changed();
        byte[] bytes=new byte[stream.Length];stream.ReadExactly(bytes);
        string text=Utf8.GetString(bytes);
        var matches=Row.Matches(text);
        var kv=KeyValue.LoadFromString(text.TrimStart('\uFEFF'))??throw Changed();
        if(kv.Name!="AppState"||matches.Count!=1||
           kv.Children.Select(c=>c.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=kv.Children.Count||
           kv["appid"].AsUnsignedInteger()!=AsaInstall.Id||kv["buildid"].AsUnsignedInteger()!=game.Build||
           !string.Equals(kv["installdir"].Value,AsaInstall.Folder,StringComparison.OrdinalIgnoreCase)||
           kv["AutoUpdateBehavior"].Value!=matches[0].Groups[1].Value)throw Changed();
        ulong owner=kv["LastOwner"].AsUnsignedLong();
        if(owner==0)throw Changed();
        var value=matches[0].Groups[1];
        int position=Utf8.GetByteCount(text.AsSpan(0,value.Index));
        if(bytes[position]!=(byte)value.Value[0])throw Changed();
        return (new(owner,value.Value[0]-'0',PatchLedger.Hash(bytes),PatchStore.Identity(stream,lib.Acf)),bytes,position);
    }
    internal static AsaSteamPolicy Inspect(AsaInstall game)=>Read(game).Policy;
    internal static AsaSteamPolicy RequireIdle(AsaInstall game,Action quiet)
    {
        quiet();
        if(!game.CanPlan||game.Lib.IsTransferring||PatchLedger.Pending(game.Lib)||
           AsaInstall.Read(game.Lib)?.Mark!=game.Mark)throw Changed();
        var policy=Inspect(game);
        PatchCommit.Check(game,policy.Owner,game.Target!=0?game.Target:game.Build);
        return policy;
    }
    internal AsaSteamPolicy Set(AsaInstall game,int choice,Action quiet)
    {
        if(choice is <0 or >3||choice!=OnLaunch&&Behavior!=OnLaunch)throw Changed();
        if(RequireIdle(game,quiet)!=this)throw Changed();
        if(choice==Behavior)return this;
        var lib=game.Lib;
        PathRules.RequireNtfs(lib.Root);
        if((System.IO.File.GetAttributes(lib.Acf)&(FileAttributes.ReadOnly|FileAttributes.Encrypted|FileAttributes.Compressed))!=0)throw Changed();
        var (before,raw,offset)=Read(game);
        if(before!=this)throw Changed();
        raw[offset]=(byte)('0'+choice);
        string newHash=PatchLedger.Hash(raw);
        var updated=KeyValue.LoadFromString(Utf8.GetString(raw).TrimStart('\uFEFF'))??throw Changed();
        if(updated["AutoUpdateBehavior"].Value!=choice.ToString(CultureInfo.InvariantCulture))throw Changed();
        PathRules.CheckNoLinks(lib.Work);Directory.CreateDirectory(lib.Work);PathRules.CheckNoLinks(lib.Work);
        string prefix=Path.Combine(lib.Work,"update-preference-"+Guid.NewGuid().ToString("N"));
        string temp=prefix+".tmp",old=prefix+".previous";
        Stamp? staged=null;
        try{
            using(var f=PatchStore.At(temp,create:true)){
                staged=PatchStore.Identity(f,temp);f.Write(raw);f.Flush(true);
            }
            if(PatchLedger.Digest(temp)!=newHash||RequireIdle(game,quiet)!=this)throw Changed();
            quiet();
            if(Inspect(game)!=this||System.IO.File.Exists(old)||Directory.Exists(old))throw Changed();
            System.IO.File.Replace(temp,lib.Acf,old,false);
            var result=Inspect(game);
            // Keep the displaced file if any external modification is detected.
            if(result.Digest!=newHash||result.Behavior!=choice||result.Owner!=Owner||
               PatchLedger.Digest(old)!=Digest)throw Changed();
            using(var f=PatchStore.At(old,File,readOnly:true)){}
            System.IO.File.Delete(old);
            return result;
        }finally{
            if(staged!=null&&System.IO.File.Exists(temp)){
                using(var f=PatchStore.At(temp,staged,readOnly:true)){}
                System.IO.File.Delete(temp);
            }
        }
    }
}
