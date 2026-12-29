using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed partial class Launcher
{
    Border? updateMark;
    LiteRelease? newest;
    bool checkingFeed,feedError,feedChecked,updateOpen;
    readonly CancellationTokenSource updateLife=new();
    bool UpgradeOffered=>newest!=null&&newest.Number.CompareTo(ReleaseNumber.Current)>0;
    void InitUpdates()
    {
        if(preview)return;
        Loaded+=(_,_)=>{if(settings.NotifyReleases&&!feedChecked)_=CheckFeed();};
        Closed+=(_,_)=>{updateLife.Cancel();updateLife.Dispose();};
    }
    void UpdateBeacon()
    {
        if(updateMark!=null)updateMark.Visibility=UpgradeOffered?Visibility.Visible:Visibility.Collapsed;
    }
    async Task CheckFeed()
    {
        if(preview||checkingFeed)return;
        checkingFeed=true;feedError=false;
        if(updateOpen)Updates();
        try{
            newest=await GitHubFiles.Latest(updateLife.Token);
            if(newest==null)feedError=true;
        }catch(Exception e)when(e is System.Net.Http.HttpRequestException or IOException or OperationCanceledException or
            JsonException or InvalidOperationException or FormatException or ArgumentException){feedError=true;}
        finally{feedChecked=true;checkingFeed=false;}
        if(updateLife.IsCancellationRequested)return;
        UpdateBeacon();if(updateOpen)Updates();
        if(UpgradeOffered&&settings.NotifyReleases&&releaseNotice!=newest!.Number.Tag){
            releaseNotice=newest.Number.Tag;
            Announce("ARK Lite",L.S("Доступно обновление")+"   ·   "+newest.Number.Label);
        }
    }

    void Updates()
    {
        var back=preview?new ReleaseNumber(2,4,0,2):AppSwitch.Previous()?.Number;
        var c=Dialog(L.S("Обновления ARK Lite"),698,back==null?526:614,Options);
        updateOpen=true;
        c.T("ARK Lite   "+ReleaseNumber.Current.Tag,31,72,640,17,Mint,600);
        var toggle=c.Hit(L.S("Проверять при запуске"),30,112,638,83,()=>{
            settings=settings with{NotifyReleases=!settings.NotifyReleases};Save2();Updates();
            if(settings.NotifyReleases&&!feedChecked)_=CheckFeed();
        },Card,Line).Face();
        toggle.T(L.S("Проверять при запуске"),17,10,491,17,Text,600);
        toggle.T(L.S("Запрос списка релизов GitHub, включая бета-версии."),17,41,586,14,Sub);
        toggle.Toggle(572,15,settings.NotifyReleases);
        string status=checkingFeed?L.S("Проверяю GitHub…"):feedError?L.S("Проверка недоступна. Повтори позже."):
            UpgradeOffered?L.S("Доступна версия ")+newest!.Number.Tag:
            feedChecked?L.S("У тебя актуальная версия"):L.S("Проверка ещё не выполнялась");
        c.T(status,31,222,637,19,feedError?Gold:Text,600);
        if(UpgradeOffered){
            var next=newest!;
            c.Para(L.S("Проверим архив с GitHub, сохраним текущую версию и перезапустим лаунчер. Ярлык останется прежним. Бета без цифровой подписи."),31,267,632,99,16,Sub);
            c.Action(L.S("Установить рядом"),29,365,258,46,()=>PickUpdate(next),"folder",false,true,Mint).IsEnabled=!checkingFeed&&!feedError;
            c.T(Catalog.SimpleSize(next.Zip.Size)+"    ·    GitHub",309,375,353,15,Sub,550,TextAlignment.Right).ToolTip="SHA-256  "+next.Zip.Hash;
        }else{
            c.Para(L.S("Обновления устанавливаются только по твоей команде. Игры, моды и сохранения остаются на месте."),31,268,630,99,16,Sub);
        }
        c.Action(L.S("Назад"),30,442,141,52,Options,"back");
        c.Action(L.S("Проверить"),181,442,189,52,()=>_=CheckFeed(),"refresh",!UpgradeOffered).IsEnabled=!checkingFeed;
        if(UpgradeOffered)c.Action(L.S("Обновить и перезапустить"),382,442,286,52,()=>SwitchVersion(newest),"download",true).IsEnabled=!checkingFeed&&!feedError;
        if(back!=null){
            c.Rule(30,520,638);
            c.T(L.S("Прошлая версия")+"   ·   "+back.Badge,31,547,366,16,Sub,600);
            c.Action(L.S("Вернуть версию"),403,534,265,48,()=>Question(L.S("Вернуть версию?"),
                back.Tag+"\n"+L.S("Лаунчер проверит сохранённую копию и перезапустится. В старой версии могут быть свои настройки."),L.S("Вернуть версию"),()=>SwitchVersion(null),Updates),"restore");
        }
    }
    void SwitchVersion(LiteRelease? release)
    {
        if(preview||Busy())return;
        AppSwitch.RequireLocation(AppSwitch.Home,GameRoot,ServerRoot);
        WorkTask(async job=>{
            try{await AppSwitch.Switch(release,job);}
            catch(System.Net.Http.HttpRequestException){throw new IOException(L.S("Не удалось скачать обновление с GitHub. Проверь подключение."));}
            catch(UnauthorizedAccessException){throw VerifiedBundle.Invalid();}
            return Close;
        },false);
    }
    void PickUpdate(LiteRelease release)
    {
        if(preview||Busy())return;
        string here=Path.GetFullPath(AppContext.BaseDirectory);
        var dialog=new OpenFolderDialog{Title=L.S("Выбери папку для новой версии"),InitialDirectory=here,Multiselect=false};
        if(dialog.ShowDialog(this)!=true)return;
        string root=dialog.FolderName;
        PathRules.CheckNoLinks(root);
        var dest=Path.Combine(root,"ARK Lite "+release.Number.Label);
        foreach(var location in new[]{GameRoot,ServerRoot}){
            if(location==null)continue;
            if(dest.StartsWith(Path.TrimEndingDirectorySeparator(location)+"\\",StringComparison.OrdinalIgnoreCase))
                throw new IOException(L.S("Выбери папку вне игры и сервера."));
        }
        Question(L.S("Установить обновление?"),release.Number.Tag+"    ·    "+Catalog.SimpleSize(release.Zip.Size)+"\n"+dest+"\n\n"+
            L.S("Источник — GitHub, TogenTN/ARK-Lite. Бета без цифровой подписи."),L.S("Установить рядом"),()=>{
            WorkTask(async job=>{
                string folder=await UpdatePackage.Install(release,root,job);
                return ()=>Info(L.S("Новая версия готова"),L.S("Закрой текущий лаунчер и открой ArkLite.exe в новой папке.")+"\n"+folder,
                    ()=>Reveal(folder),L.S("Открыть папку"));
            },false);
        },Updates);
    }
}
