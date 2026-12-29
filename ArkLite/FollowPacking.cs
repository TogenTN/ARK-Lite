using ArkLite.Delta;
using System.Windows;
namespace ArkLite;

// Separate from Steam sign-in. The receipt binds this switch to the exact folder,
// owner and selected maps. It holds neither a Steam token nor credentials.
internal sealed record FollowPacking(string Binding,string Content,bool Paused=false)
{
    internal static string Stamp(AsaInstall game)
    {
        var directory=DirectoryIndex.FolderIdentity(game.Root);
        var owner=AsaSteamPolicy.Inspect(game).Owner;
        return EditionStamp.Key(game.Lib.Root.ToUpperInvariant()+"|"+directory+"|"+owner+"|"+AsaConsent.MapKey(game));
    }
    internal static FollowPacking New(AsaInstall game)=>new(Stamp(game),EditionStamp.Of(game).Content);
    internal bool Matches(AsaInstall game)=>Binding==Stamp(game);
    internal bool Waiting(AsaInstall game)=>!Paused&&game.Ready&&Content!=EditionStamp.Of(game).Content;
    internal static AsaList Replaced(AsaList current)=>new(current.Report,current.Files.Where(f=>
        f.Replaced&&f.Eligible&&!f.Large&&!f.Owned&&f.Mode==null&&f.Package.Hash.Length==20&&
        AsaWrite.Small(f.Relative,f.Size)&&f.Package.Length==f.Size).ToArray());
    internal static FollowPacking? Read(string file)
    {
        if(!File.Exists(file))return null;
        var receipt=LocalStore.Read<FollowPacking>(file,4096);
        if(receipt.Content=="off"&&receipt.Binding=="off")return null;
        if(receipt.Content is not {Length:64}||receipt.Binding is not {Length:64}||
           !receipt.Content.All(char.IsAsciiHexDigit)||!receipt.Binding.All(char.IsAsciiHexDigit))throw new InvalidDataException();
        return receipt;
    }
    internal static void Save(string file,FollowPacking? next)=>LocalStore.Save(file,next??new("off","off"));
}

internal sealed class QuietUpdates
{
    string? change;
    long detected;
    internal bool Ready(string? content,long now)
    {
        if(content==null||change!=content||now<detected){
            detected=now;change=content;return false;
        }
        return now-detected>=30_000;
    }
}

internal sealed partial class Launcher
{
    readonly QuietUpdates stable=new();
    FollowPacking? follow;
    bool invalidFollow;
    static string FollowFile=>Path.Combine(LocalStore.Folder,"packing-asa-v28.json");
    void LoadPacking()
    {
        if(preview)return;
        try{follow=FollowPacking.Read(FollowFile);}
        catch(Exception e)when(LocalError(e)){invalidFollow=true;follow=null;}
    }
    void SetPacking(FollowPacking? next)
    {
        if(!preview)FollowPacking.Save(FollowFile,next);
        follow=next;invalidFollow=false;stable.Ready(null,0);
    }
    void ToggleAsaPack(Action back)
    {
        if(Busy())return;
        if(follow!=null||invalidFollow){SetPacking(null);back();return;}
        if(deskGame is not {Ready:true} game){Info("Ascended",L.S("Проверь установку Ascended в Steam."),back);return;}
        Question(L.S("Автосжатие")+"   ·   Ascended",L.S("После обновления сожмём заново только заменённые пакеты быстрого режима. Дождёмся закрытия игры, сервера и Steam. Большие пакеты останутся для ручной проверки."),
            L.S("Включить"),()=>{
                try{
                    if(!preview&&(AsaInstall.Read(game.Lib)?.Mark!=game.Mark||game.Lib.IsTransferring||PatchLedger.Pending(game.Lib)))
                        throw AsaSteamPolicy.Changed();
                    SetPacking(preview?new(new string('a',64),new string('b',64)):FollowPacking.New(game));
                    back();
                }catch(Exception e)when(LocalError(e)){Info("Ascended",L.S("Проверь установку Ascended в Steam."),back);}
            },back);
    }
    void CheckPacking()
    {
        if(preview||current!=null||folded||exitAfter||asaClosed||asaCheck!=null||modal.Visibility==Visibility.Visible||
            follow is not {Paused:false} choice||deskGame is not {} game||client is not {} steam||!choice.Waiting(game)){
            stable.Ready(null,0);return;
        }
        try{
            var active=GameActivity.Read();
            if(active.Ascended||active.Evolved||active.Steam||game.Lib.IsTransferring||PatchLedger.Pending(game.Lib)
               ||AsaNew(game)||AsaWorlds.Interrupted(game.Lib,false)!=null){stable.Ready(null,0);return;}
            if(!stable.Ready(game.Mark,Environment.TickCount64))return;
            if(!choice.Matches(game)||choice!=FollowPacking.Read(FollowFile))throw AsaSteamPolicy.Changed();
            var libs=libraries.ToArray();
            game.CheckIdle(libs);
            // Reserve this attempt durably. A crash, cancellation or error must
            // never silently restart a stopped compression on the next tick.
            var hold=choice with{Paused=true};
            SetPacking(hold);
            RunOperation(job=>{
                void Guard(){
                    job.Token.ThrowIfCancellationRequested();
                    if(SteamFiles.Running("steam")||!hold.Matches(game)||FollowPacking.Read(FollowFile)!=hold)
                        throw AsaSteamPolicy.Changed();
                }
                Guard();game.CheckIdle(libs);
                var list=FollowPacking.Replaced(AsaFiles.Inspect(AsaCompare.Scan(game,steam,job.Token),job.Token));
                Outcome? result=list.Files.Length==0?null:AsaFiles.Apply(list,AsaAction.Quick,libs,job,Guard);
                Guard();game.CheckIdle(libs);
                return Task.FromResult<Action>(()=>{
                    if(hold!=FollowPacking.Read(FollowFile))return;
                    SetPacking(choice with{Content=EditionStamp.Of(game).Content});
                    InvalidateDesk();
                    if(result!=null){
                        AddEvent(true,GameEvent.AutoCompressed,game.Build,result.Saved);
                        if(style.NotifyGames)Announce("ARK Ascended",L.S("Освобождено ")+Catalog.SimpleSize(result.Saved));
                    }
                    if(AsaLanding)Draw();
                });
            },true,true,Operation.PackingOther);
        }catch(Exception e)when(LocalError(e)||e is FormatException){
            try{if(choice==FollowPacking.Read(FollowFile))SetPacking(choice with{Paused=true});else LoadPacking();}
            catch(Exception){invalidFollow=true;follow=null;}
            Announce("ARK Ascended",L.S("Проверь установку и выбери режим заново"));
        }
    }
}
