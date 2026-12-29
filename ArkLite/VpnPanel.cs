using System.Windows;
using System.Windows.Controls;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed partial class Launcher
{
    void DownloadVpn()
    {
        if(!preview)Process.Start(new ProcessStartInfo(RadminStatus.Download(L.Code)){UseShellExecute=true})?.Dispose();
    }
    void VpnStrip()
    {
        var vpn=Adapter();bool active=vpn.Addresses.Length>0;
        var f=view.Sheet(36,page==Deck.Host?632:643,1048,116);
        f.Box(23,30,55,55,active?Deep:Wash,14);f.Icon("online",36,43,29,active?Mint:Gold);
        f.T("Radmin VPN",98,24,157,19,Text,700);
        f.Dot(252,34,8,active?Mint:Gold);
        f.T(active?L.S("Адаптер активен"):vpn.Found?L.S("Нет подключения"):L.S("Адаптер не найден"),270,24,302,17,active?Mint:Gold,600);
        f.T(L.S("Если вы в разных сетях, обоим нужен Radmin VPN."),99,60,519,17,Sub);
        f.Action(L.S("Как настроить"),625,34,174,48,VpnHelp,"help",false,true,Sub,16).Hint(L.S("Если вы в разных сетях, обоим нужен Radmin VPN."));
        f.Action(L.S("Скачать Radmin VPN"),806,34,221,48,DownloadVpn,"external",false,false,Mint);
    }
    void VpnHelp()
    {
        var c=Dialog(L.S("Игра через Radmin VPN"),738,566);
        void Step(int i,string name,string note){
            double y=92+(i-1)*111;
            c.Dot(33,y,38,Deep);c.T(i.ToString(),33,y+5,38,18,Mint,700,TextAlignment.Center);
            c.T(name,91,y-3,605,18,Text,650);c.Para(note,91,y+30,603,76,15,Sub);
        }
        Step(1,L.S("Установите Radmin VPN"),L.S("Скачайте приложение с официального сайта и включите его на обоих ПК. В общей домашней сети можно использовать адрес локальной сети."));
        Step(2,L.S("Войдите в одну сеть"),L.S("Хост создаёт сеть в Radmin VPN, друг выбирает «Присоединиться к сети». Имя сети и пароль передайте лично."));
        Step(3,L.S("Запустите мир"),L.S("Хост нажимает «Запустить и играть» и отправляет приглашение. Друг вставляет его во вкладке «Вместе». Версия игры и моды должны совпадать."));
        c.T(L.S("Статус адаптера не подтверждает, что друг уже в вашей сети."),32,424,676,14,Gold);
        c.Action(L.S("Скачать Radmin VPN"),31,483,305,52,DownloadVpn,"external");
        c.Action(L.S("Обновить статус"),411,483,295,52,Draw,"refresh",true);
    }
    void QuickInvite(ServerPlan plan)
    {
        var vpn=Adapter();var p=plan.Info;
        string address=vpn.Unique??p.Address;
        var c=Dialog(L.S("Пригласить друга"),744,529);
        c.T(p.World.Label+"     ·     "+p.Branch+"     ·     "+p.Version,31,75,677,18,Mint,600);
        var field=c.Field(L.S("Адрес хоста в Radmin VPN или локальной сети"),address,31,126,679,253);
        c.T(vpn.Unique!=null?L.S("Адрес найден автоматически. Проверь его в Radmin VPN."):
          vpn.Addresses.Length>1?L.S("Найдено несколько адресов. Вставь свой адрес из Radmin VPN."):
          L.S("Включи Radmin VPN или введи свой адрес вручную."),32,208,674,14,Sub);
        c.Para(L.S("Отправь код другу лично. В нём есть адрес, порты, карта, версия и моды. Пароли сети и сервера в код не входят."),31,255,672,84,16,Text);
        var result=c.T("",32,346,677,15,Mint,600);
        void Copy(bool command){
            var info=(p with{Address=field.Text}).Checked();
            var value=command?Listing.ConsoleJoin(info.Address,info.GamePort):PlayAddress.Invite(info);
            if(!preview)Clipboard.SetText(value);
            result.Text=command?L.S("Скопировано")+"    ·    "+value:L.S("Код скопирован. Вставь его в поле «Вместе» на втором ПК.");
        }
        c.Action(L.S("Команда для консоли"),31,410,287,54,c.Validate(338,64,()=>Copy(true)),"console");
        c.Action(L.S("Скопировать приглашение"),331,410,380,54,c.Validate(338,64,()=>Copy(false)),"copy",true);
        c.Action(L.S("Как настроить Radmin VPN"),168,470,408,43,VpnHelp,"help",false,true,Sub);
    }
}
