namespace ArkLite;
internal sealed partial class Launcher
{
    // Isolated UI fixtures. Never connect, register or touch a Steam library.
    void AsaSample(int page)
    {
        if(!preview)throw new InvalidOperationException();
        if(page==169){AsaOptions(Dismiss);return;}
        if(page is 170 or 171){AsaConfirm(page==170?AsaMode.Alert:AsaMode.Automatic,Dismiss);return;}
        var list=DemoAsa();
        var game=list.Game;
        var patch=new ReleaseInfo(game.Build+1,game.Depots.Select(d=>new Published(
            AsaCatalog.Packs.Single(p=>p.Depot==d.Id),d.Manifest+1,d.Size,6000,"public")).ToArray(),AsaInstall.Id);
        AsaMode mode=page switch{175 or 186=>AsaMode.Off,176 or 182 or 185=>AsaMode.Alert,_=>AsaMode.Automatic};
        var quote=new PatchQuote(game.Build,patch.Build,12_354_000_000,309_000_000_000,9_214_000_000);
        asaChoice=new(Guid.NewGuid(),game.Lib.Root,new(2,4),21,AsaConsent.MapKey(game),mode,0,
            mode==AsaMode.Automatic?10*AsaConsent.GB:0,page is 174 or 191 or 192);
        if(page==181)asaChoice=asaChoice with{Last=new(quote.From,quote.To,quote.Network,quote.Reused,123)};
        asaChecked=DateTimeOffset.Now;
        asaReport=page switch{
            173=>new(AsaPhase.OverLimit,patch,quote),174=>new(AsaPhase.Paused),175 or 186=>AsaReportState.Off,
            176=>new(AsaPhase.AuthExpired,patch),178 or 180=>new(AsaPhase.CloseSteam,patch),
            181=>new(AsaPhase.Applied,patch,quote),182 or 185=>new(AsaPhase.Available,patch),
            183=>new(AsaPhase.Insufficient,patch,quote,8_500_000_000),184=>new(AsaPhase.Offline),
            187=>new(AsaPhase.NeedsSetup),188=>new(AsaPhase.Missing),189=>new(AsaPhase.Playing),
            190=>new(AsaPhase.Ready,patch),191=>new(AsaPhase.Inspect,patch),192=>new(AsaPhase.Recovery),
            _=>new(AsaPhase.Current)
        };
        switch(page){
            case 175:AsaRestoreChoice(asaChoice,Dismiss);return;
            case 177:asaChoice=null;asaInvalid=true;break;
            case 178:AsaHome(list);return;
            case 179:AsaCapEditor(asaChoice,Dismiss);return;
            case 180:AsaUpdates(list);return;
            case 185:asaUnread=true;Brand();return;
        }
        AsaOptions(Dismiss);
    }
}
