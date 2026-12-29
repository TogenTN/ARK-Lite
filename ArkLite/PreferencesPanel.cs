using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using static ArkLite.Ui;

namespace ArkLite;

internal sealed partial class Launcher
{
    void Options()=>PreferencesPage(0);
    void PreferencesPage(int tab)
    {
        var c=Dialog(L.S("Настройки лаунчера"),800,671);
        void Again()=>PreferencesPage(tab);
        void RefreshOptions(){
            holdFrame=true;
            try{Draw();Again();}
            finally{holdFrame=false;FitStudio();}
        }
        void Apply(){Save2();RefreshOptions();}
        void Set(LauncherStyle value){ChooseStyle(value);RefreshOptions();}
        string[] names=[L.S("Основные"),L.S("Оформление"),L.S("Нагрузка"),L.S("События")];
        for(int i=0;i<4;i++){
            int index=i;bool on=i==tab;
            var btn=c.Hit(names[i],30+186*i,74,181,44,()=>PreferencesPage(index),on?Deep:Card,on?Mint:Line);
            btn.Face().T(names[i],5,9,171,17,on?Mint:Sub,650,TextAlignment.Center);
            AutomationProperties.SetItemStatus(btn,on?L.S("Вкл."):L.S("Выкл."));
        }
        void ToggleAt(int y,string name,string hint,bool enabled,Action flip,string icon,bool available=true)
        {
            bool showNote=!available||name==L.S("Запускать вместе с Windows")||hint==L.S("На паузе. Нажми, чтобы сбросить режим и включить заново.");
            var button=c.Hit(name,30,y,738,70,flip,Card,Line).Hint(hint);
            var row=button.Face();
            row.Icon(icon,17,23,24,Mint);
            row.T(name,58,showNote?7:21,559,18,Text,650);
            if(showNote)row.T(hint,58,36,570,16,available?Sub:Gold);
            string state=available?enabled?L.S("Вкл."):L.S("Выкл."):"—";
            row.T(state,584,21,78,16,enabled?Mint:Sub,600,TextAlignment.Right);
            row.Toggle(680,24,enabled);
            button.IsEnabled=available;
            AutomationProperties.SetItemStatus(button,state);
            AutomationProperties.SetHelpText(button,hint);
        }
        void Row(int y,string title,int[] items,int value,Func<int,string> label,Action<int> set)
        {
            c.T(title,33,y,728,17,Text,650);
            int width=744/items.Length;
            for(int i=0;i<items.Length;i++){
                int v=items[i];bool on=v==value;
                var button=c.Hit(label(v),31+width*i,y+40,width-7,48,()=>set(v),on?Deep:Card,on?Mint:Line);
                button.Face().T(label(v),4,12,width-15,16,on?Mint:Sub,650,TextAlignment.Center);
                button.Hint(title+"  ·  "+label(v));
                AutomationProperties.SetItemStatus(button,on?L.S("Вкл."):L.S("Выкл."));
            }
        }
        switch(tab){
        case 0:
            var login=preview?null:LoginStart.Current();
            var status=login?.Read()??new LoginStatus(exampleLoginStart?LoginState.On:LoginState.Off);
            string hint=status.State switch{
                LoginState.OtherVersion=>L.S("Запускается другая версия. Нажми, чтобы выбрать эту."),
                LoginState.Conflict=>L.S("Имя ARK Lite занято другим ярлыком в автозагрузке."),
                LoginState.Unavailable=>L.S("Папка автозагрузки Windows недоступна."),
                _=>L.S("При входе откроется только лаунчер.")
            };
            ToggleAt(145,L.S("Запускать вместе с Windows"),hint,status.State==LoginState.On,()=>{
                try{
                    if(preview)exampleLoginStart=!exampleLoginStart;
                    else login!.Change(status);
                    Options();
                }catch(Exception ex)when(LoginStart.Expected(ex)){
                    Info(L.S("Запускать вместе с Windows"),LoginStart.Failed().Message,Options);
                }
            },"monitor",status.State is not (LoginState.Conflict or LoginState.Unavailable));
            ToggleAt(226,L.S("Сворачивать в трей"),L.S("Значок останется у часов. Крестик закроет лаунчер."),style.ToTray,
                ()=>Set(style with{ToTray=!style.ToTray}),"shrink");
            ToggleAt(307,L.S("Щадящая обработка"),L.S("Один файл за раз. При установке по частям до двух запросов."),
                quiet,()=>{quiet=!quiet;SavePreferences();Apply();},"leaf");
            c.Rule(31,392,737);
            c.Tile(UpgradeOffered?L.S("Доступно обновление"):L.S("Обновления ARK Lite"),ReleaseNumber.Current.Tag,"refresh",30,421,362,117,Updates,UpgradeOffered?Gold:Mint);
            c.Tile(L.S("Автообновление ASA"),AsaModeLabel(asaChoice?.Mode??AsaMode.Off),"download",406,421,362,117,()=>AsaOptions(Options));
            break;
        case 1:
            c.T(L.S("Фон")+"    ·    "+(AsaLanding?"Ascended":"Evolved"),32,141,645,16,Sub,600);
            void Picture(bool rex,int left){
                string label=rex?L.S("Тираннозавр"):L.S("Рассвет");
                bool active=Jungle==rex;
                var p=c.Hit(label,left,178,362,107,()=>Set(style.Picture(AsaLanding,rex)),Card,active?Mint:Line).Hint(L.S("Поменять картинку для выбранной игры.")).Face();
                p.At(new Border{Background=new ImageBrush(Panorama(rex)){Stretch=Stretch.UniformToFill},CornerRadius=new(8)},3,3,356,101);
                p.Box(3,3,356,101,"Transparent",8).Background=new LinearGradientBrush(B("#070E1720").Color,B("#EF06131F").Color,90);
                p.T(label,16,69,273,16,Text,650);
                p.Mark(321,68,active,true);
            }
            Picture(false,31);Picture(true,406);
            c.T(L.S("Цвет"),32,304,183,16,Sub,600);
            for(int i=0;i<3;i++){
                int id=i;bool on=settings.Accent==i;
                var cell=c.Hit(AccentNames[i],31+i*248,339,240,45,()=>{Ui.Accent=id;settings=settings with{Accent=id};Apply();},on?Deep:Card,on?Mint:Line).Face();
                cell.Dot(18,16,13,Ui.Accents[i]).Background=(SolidColorBrush)new BrushConverter().ConvertFromString(Ui.Accents[i])!;
                cell.T(AccentNames[i],48,10,175,15,Text,600);
            }
            ToggleAt(410,L.S("Плавные переходы"),L.S("Анимация кнопок, окон и панорамы."),settings.Motion,()=>{settings=settings with{Motion=!settings.Motion};Apply();},"art");
            ToggleAt(489,L.S("Звуки интерфейса"),L.S("Короткий щелчок при нажатии на кнопку."),settings.Audio,()=>{settings=settings with{Audio=!settings.Audio};Apply();},"sound");
            break;
        case 2:
            Row(154,L.S("Процессор"),LoadBudget.CpuLevels,style.Cpu,v=>v==0?L.S("Без лимита"):v+"%",v=>Set(style with{Cpu=v}));
            Row(278,L.S("Обработка файлов"),LauncherStyle.Limits,style.Limit,v=>v==0?L.S("Без лимита"):L.F($"{v} МБ/с"),v=>Set(style with{Limit=v}));
            var note=c.Sheet(31,403,736,137);
            note.Icon("info",21,24,24,Mint);
            note.Para(L.S("Лимиты для новых задач ARK Lite. Скорость усредняется по файлам и блокам. При сжатии одного файла нагрузка может временно превысить лимит. На игры это не влияет."),61,21,651,96,16);
            break;
        case 3:
            bool canPack=preview||installed?.Complete==true&&installed.Branch!=null;
            ToggleAt(140,L.S("Автосжатие")+"   ·   Evolved",canPack?L.S("Сжимать новые файлы после обновлений"):L.S("Сначала установи ARK"),auto,
                ()=>{if(preview)auto=!auto;else ChangeAuto();RefreshOptions();},"max",canPack);
            bool needReset=invalidFollow||follow?.Paused==true;
            bool canFollow=needReset||follow!=null||deskGame?.Ready==true;
            ToggleAt(222,L.S("Автосжатие")+"   ·   Ascended",needReset?L.S("На паузе. Нажми, чтобы сбросить режим и включить заново."):
                canFollow?L.S("Только заменённые пакеты быстрого режима после выхода из Steam."):L.S("Проверь установку Ascended в Steam."),
                follow is {Paused:false},()=>ToggleAsaPack(Again),"max",canFollow);
            c.Rule(31,309,737);
            ToggleAt(339,L.S("Уведомления об обновлениях"),L.S("Изменения в Steam и результаты обновления ASA."),style.NotifyGames,
                ()=>Set(style with{NotifyGames=!style.NotifyGames}),"refresh");
            ToggleAt(425,L.S("Друзья в сети"),L.S("Только друзья, добавленные в ARK Lite. Видимость включается отдельно."),style.NotifyFriends,
                ()=>{arrivals.Observe([],false,0);Set(style with{NotifyFriends=!style.NotifyFriends});},"people");
            c.Action(L.S("История"),28,516,238,46,ActivityView,"clock",false,true,Mint);
            break;
        }
        c.Rule(31,577,737);
        c.Action(L.S("Язык")+"   ·   "+L.Current.Native,26,596,290,50,Languages,"globe",false,true,Mint);
        c.Action(L.S("Готово"),558,596,210,50,Dismiss,"check",true);
    }
}
