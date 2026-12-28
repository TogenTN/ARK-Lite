using static ArkLite.Ui;
namespace ArkLite;

internal sealed record SyncList(ulong[] Needed,ulong[] Missing)
{
    internal static SyncList Compare(IEnumerable<ulong> wanted,IEnumerable<ulong> installed){
        var all=wanted.Distinct().ToArray();
        if(all.Length>200||all.Any(id=>id==0||id>9999999999999999999UL))throw new InvalidDataException(L.S("Укажи числовые ID модов через запятую."));
        return new(all,all.Except(installed).ToArray());
    }
}

internal sealed partial class Launcher
{
    void SyncMods(ulong[] requested,Action back,int pageNumber=0,string? serverDirectory=null)
    {
        bool separate=serverDirectory!=null&&!EqualRoot(serverDirectory,GameRoot);
        var info=SyncList.Compare(requested,separate&&!preview?Workshop.Ready(serverDirectory!):ReadyMods());
        var missing=info.Missing;
        int pageIndex=Math.Clamp(pageNumber,0,Math.Max(0,(missing.Length-1)/4));
        var c=Dialog(L.S("Синхронизация модов"),806,650,back);
        int ready=info.Needed.Length-missing.Length;
        c.T(L.F($"Установлено {ready} из {info.Needed.Length}"),31,73,480,19,Text,650);
        void Refresh(){
            modsRead=false;
            if(lobbyShare!=null)contacts.Activity=contacts.Activity with{Lobby=LiveLobby()};
            SyncMods(requested,back,pageIndex,serverDirectory);
        }
        c.Action(L.S("Обновить"),566,59,209,44,Refresh,"refresh",false,true,Mint);
        c.Box(31,115,744,8,Wash,4);
        if(ready>0)c.Box(31,115,744d*ready/info.Needed.Length,8,Mint,4);
        if(missing.Length==0){
            c.Icon("check",375,211,52,Mint);
            c.T(L.S("Все моды установлены"),45,290,716,24,Text,650,System.Windows.TextAlignment.Center);
            c.Para(L.S("Файлы найдены в ARK. Дождись обновлений Steam. Порядок модов при входе задаёт сервер."),105,352,592,111,16,Sub);
        }else{
            c.Para(separate?L.S("У сервера своя папка. Перенеси установленные моды вместе с файлами .mod в ShooterGame/Content/Mods сервера и обнови список."):L.S("Открой каждый недостающий мод и нажми «Подписаться» в Steam. Дождись загрузки, запусти ARK для установки и обнови список."),31,147,744,69,15,Sub);
            int n=0;
            foreach(ulong id in missing.Skip(pageIndex*4).Take(4)){
                int y=223+n++*68;
                var row=c.Sheet(31,y,744,60);
                row.T((Array.IndexOf(info.Needed,id)+1).ToString("00"),15,18,41,15,Mint,650);
                row.T(ModTitle(id),63,7,423,16,Text,600).ToolTip=ModTitle(id);
                row.T("Steam Workshop   ·   "+id,63,30,409,13,Sub);
                row.Action(L.S("Открыть мод"),507,8,226,44,()=>{
                    if(!preview)SteamFiles.Open(Workshop.Uri(id));
                },"external");
            }
            c.Pager(pageIndex,missing.Length,4,607,499,p=>SyncMods(requested,back,p,serverDirectory));
            c.T(L.S("Лишние моды и подписки сохранятся."),32,509,557,14,Sub);
        }
        c.Action(L.S("Назад"),31,568,179,51,back,"back");
        System.Windows.Controls.Button? copyButton=null;
        copyButton=c.Action(L.S("Скопировать список"),225,568,268,51,()=>{
            NotifyCopy(string.Join(",",info.Needed),copyButton!);
        },"share",false,true,Mint);
        if(separate)c.Action(L.S("Папка сервера"),507,568,268,51,()=>Reveal(serverDirectory!),"folder",true);
        else if(installed!=null&&missing.Length>0)c.Action(L.S("Запустить ARK"),507,568,268,51,LaunchGame,"play",true);
    }
}
