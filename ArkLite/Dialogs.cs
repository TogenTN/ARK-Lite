using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using static ArkLite.Ui;
namespace ArkLite;

internal sealed partial class Launcher
{
    void Dismiss()
    {
        EndShortcut();updateOpen=false;paintFriendDialog=friendCountdown=null;escape=null;modal.Children.Clear();modal.Visibility=Visibility.Collapsed;view.IsEnabled=true;
    }
    Canvas Dialog(string title,double width,double height,Action? close=null,bool locked=false)
    {
        EndShortcut();updateOpen=false;paintFriendDialog=friendCountdown=null;modal.Children.Clear();view.IsEnabled=false;modal.Visibility=Visibility.Visible;
        modal.Background=B("#BD03080E");
        var c=modal.Panel(Math.Round((W-width)/2),Math.Round((H-height)/2),width,height);
        DragSurface(c);
        c.Box(0,0,width,height,"#111C25",18,"#344B59",1);
        c.T(title,29,21,width-100,24,Text,650);
        if(!locked){
            escape=close??Dismiss;
            c.Tool(L.S("Закрыть"),"close",width-61,19,42,42,escape);
        }else{
            c.Tool(L.S("Свернуть"),"minus",width-61,19,42,42,()=>WindowState=WindowState.Minimized);
            escape=null;
        }
        KeyboardNavigation.SetTabNavigation(c,KeyboardNavigationMode.Cycle);Animate(c);
        return c;
    }
    void Info(string title,string message,Action? after=null,string? label=null)
    {
        var c=Dialog(title,604,322,after);
        c.Para(message,29,81,546,153,16);
        c.Action(label??L.S("Понятно"),29,247,546,48,after??Dismiss,accent:true);
    }
    internal void Fault(Exception e)
    {
        if(current!=null){if(folded)Info(L.S("Не удалось завершить"),Program.SafeError(e));else StopCurrent();return;}
        Info(L.S("Не удалось завершить"),Program.SafeError(e),()=>{Dismiss();Draw();});
    }
    void Drives(int offset=0)
    {
        var c=Dialog(L.S("Библиотека Steam"),640,555);
        c.Para(L.S("Выбери локальный диск NTFS. Если диска нет в списке, добавь его в Steam → Настройки → Хранилище."),30,70,571,63);
        int n=0;
        foreach(var l in libraries.Skip(offset).Take(4)){
            var b=c.Hit(l.Root,30,143+n*69,580,60,()=>{library=l;if(installed==null&&File.Exists(l.Recipe))ResumeSelection(l);Draw();},
                l==library?Deep:Card,l==library?Mint:Line);
            b.ToolTip=l.Root;
            var row=b.Face();row.Icon("disk",15,17,24,Mint);
            row.T(l.Root,55,7,466,16,Text,600);row.T(l.Signature,55,32,455,13,Sub);row.Mark(539,20,l==library,true);n++;
        }
        if(n==0)c.Para(L.S("Добавь библиотеку в Steam и нажми «Обновить»."),30,168,567,80);
        if(offset>0)c.Action(L.S("Назад"),30,419,135,34,()=>Drives(offset-4),"back",false,true,Mint);
        if(offset+4<libraries.Count)c.Action(L.S("Ещё диски"),450,419,160,34,()=>Drives(offset+4),"next",false,true,Mint);
        c.Action(L.S("Открыть хранилище"),30,475,276,49,()=>SteamFiles.Open("steam://settings/storage"),"external");
        c.Action(L.S("Обновить"),322,475,288,49,()=>{Refresh();Drives();},"refresh",true);
    }
    void Help()
    {
        var c=Dialog(L.S("Как пользоваться ARK Lite"),764,662);
        void Row(int y,string icon,string name,string content)
        {
            c.Icon(icon,31,y+3,22,Mint);
            c.T(name,68,y-1,646,17,Text,650);
            c.Para(content,68,y+29,655,73,14.5);
        }
        Row(75,"download",L.S("Через Steam"),
            L.S("В свойствах ARK выбери ветку preaquatica и нужные DLC. Оставь лаунчер открытым. Когда Steam закончит установку, начнётся сжатие выбранным способом."));
        Row(177,"qr",L.S("Сразу сжимать · бета"),
            L.S("Нужны лицензия, мобильный Steam и пустая папка назначения. SteamKit2 получает файлы с серверов Steam. Проверяй название устройства при входе. Никому не отправляй QR-код."));
        Row(287,"max",L.S("Режимы и размеры"),
            L.S("XPRESS4K экономит время, XPRESS8K даёт баланс, LZX сильнее сжимает. Умный режим подбирает способ по размеру и типу файла. Оценки основаны на выборке preaquatica."));
        Row(397,"game",L.S("Игра с друзьями"),
            L.S("Сверь ветку, версию сервера, карту и моды. Кнопка «Играть» открывает Steam. Если сервер допускает запуск без BattlEye, выбери соответствующий штатный вариант в Steam."));
        c.Para(L.S("Для обновлений и распаковки нужен запас места. После обновления часть файлов может снова занять больше места."),31,507,697,51,14,Gold);
        c.Rule(30,570,704);
        c.Action(L.S("О программе и лицензии"),30,592,268,43,About,"info",false,true,Sub,14);
        c.Action(L.S("Возможности"),313,587,207,48,HelpTwo,"grid");
        c.Action(L.S("Понятно"),551,587,182,48,Dismiss,accent:true);
    }
    void HelpTwo()
    {
        var c=Dialog(L.S("Что умеет ARK Lite"),808,702,Help);
        void Item(int y,string icon,string title,string note){
            c.Icon(icon,31,y,23,Mint);c.T(title,72,y-3,684,17,Text,650);
            c.Para(note,72,y+28,692,71,15,Sub);
        }
        Item(79,"people",L.S("Игра с другом"),L.S("В одной сети Radmin VPN откройте «Вместе» → «Мой код и друзья». Поделись кодом AF2- и прими заявку. Для входа на сервер можно вставить приглашение ARK1/."));
        Item(184,"rack",L.S("Свой выделенный сервер"),L.S("Выбери мир и рейты. Перед первым запуском проверь папку и нажми «Запустить и запомнить». Порты, моды и защита находятся в «Все параметры»."));
        Item(287,"max",L.S("Продолжить сжатие"),L.S("После проверки выбери «Экспресс» для крупных файлов или полное сжатие. После остановки лаунчер учтёт готовые файлы и запомнит выбранный порог."));
        Item(392,"monitor",L.S("Настройка игры"),L.S("В «Инструментах» есть мониторинг, профили графики, моды и очистка. Лаунчер сохраняет прежнюю графику. Подписки и отключение DLC подтверждаются в Steam."));
        Item(497,"grid","Steam Lite",L.S("Показывает ресурсы других игр с подходящими форматами. Перед сжатием или возвратом закрой игру и Steam. Совместимость зависит от конкретной игры."));
        c.Rule(30,601,748);
        c.Action(L.S("Назад"),31,622,180,49,Help,"back");
        c.Action(L.S("Понятно"),559,622,217,49,Dismiss,"check",true);
    }
    void About()
    {
        var c=Dialog("ARK Lite  "+ReleaseNumber.Current.Tag,684,535);
        c.Para(L.S("Независимая утилита для Windows 10 и 11 x64. Она не связана с Valve или Studio Wildcard. Игровые файлы в комплект не входят. Нужна лицензия Steam на выбранную игру и DLC."),30,78,622,95);
        c.Para(L.S("При установке по частям и запросе каталога серверов вход через QR-код выполняет SteamKit2. Лаунчер не сохраняет пароль и токен Steam. Пароли локального сервера могут храниться в его INI и их копиях."),30,186,623,110);
        c.Para(L.S("Используются SteamKit2 (LGPL 2.1), QRCoder, ZstdSharp и .NET (MIT), protobuf-net (Apache 2.0). Тексты лицензий и сведения об исходниках включены в программу."),30,311,624,89);
        c.T("ARK Lite  ·  © 2026 TogenTN  ·  GPL-3.0-only",30,406,624,15,Sub);
        c.Action(L.S("Лицензии"),30,453,205,48,Notices,"info");
        c.Action(L.S("Назад"),455,453,199,48,Help,"back",true);
    }
    void Notices()
    {
        var c=Dialog(L.S("Лицензии"),790,640,About);
        static string ReadNotice(string resource)
        {
            using var stream=typeof(Launcher).Assembly.GetManifestResourceStream(resource);
            using var reader=stream==null?null:new StreamReader(stream);
            return reader?.ReadToEnd()??L.S("Лицензии приложены к исходному коду.");
        }
        var text="ARK Lite  ·  Copyright (C) 2026 TogenTN  ·  GPL-3.0-only\n"+
            "ArkLite-Source.zip  ·  LICENSE  ·  LICENSING.md\n\n"+
            ReadNotice("ArkLite.License")+"\n\n"+ReadNotice("ArkLite.Notices");
        c.At(new TextBox{Text=text,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,FontSize=14,
            Foreground=B(Sub),Background=B(Bg),BorderBrush=B(Line),Padding=new Thickness(14),IsUndoEnabled=false},28,75,734,480);
        c.Action(L.S("Назад"),565,570,198,45,About,"back",true);
    }
    void StartChoice()
    {
        if(Busy())return;
        if(client==null){Process.Start(new ProcessStartInfo("https://store.steampowered.com/about/"){UseShellExecute=true})?.Dispose();return;}
        if(library==null){Drives();return;}
        if(staged&&installed!=null){Info(L.S("Игра уже найдена"),L.S("Установка по частям доступна для новой копии. Открой «Моя игра», чтобы сжать установленный ARK. Для смены версии и карт выбери «Через Steam»."));return;}
        if(staged)ConfirmStaged();else SteamWizard();
    }
    void SteamWizard()
    {
        var cfg=Choice;
        bool exists=installed!=null;
        var c=Dialog(exists?L.S("Настройки ARK в Steam"):L.S("Установка через Steam"),730,610);
        void Step(int y,int num,string name,string body,int height=70){
            c.Dot(31,y+1,31,Deep);c.T(num.ToString(),31,y+5,31,15,Mint,700,TextAlignment.Center);
            c.T(name,76,y,605,18,Text,650);
            c.Para(body,76,y+32,615,height,15);
        }
        Step(81,1,L.S("Открой свойства ARK в библиотеке Steam"),
            branch==Branch.PreAquatica?L.S("В разделе «Версии игры и бета-версии» выбери preaquatica (ASE: Pre-Aquatica). Сверь версию 358.25 с вашим сервером."):L.S("Выбери основную версию игры. В списке бета-версий отключи участие."));
        Step(196,2,L.S("Отметь дополнения в разделе DLC"),selection.Count==1?L.S("Для The Island сними галочки с дополнительных карт. Базовая карта уже входит в игру."):
            L.S("Оставь только эти карты — ")+string.Join(", ",cfg.Items.Where(p=>p.Dlc!=0).Select(p=>p.Title))+".",95);
        Step(330,3,exists?L.S("Дождись применения настроек"):L.S("Подтверди установку в Steam"),
            (exists?L.S("Steam применит выбранные настройки. "):L.F($"В окне Steam выбери диск {library?.Short} и убедись, что хватает места. "))+
            L.F($"Оставь ARK Lite открытым. После установки и сверки выбранных карт запустится сжатие {mode.Algo()}."));
        c.Para(L.S("Изменение ветки или состава DLC в Steam может потребовать загрузки других файлов. Моды загружаются отдельно."),32,450,659,59,14,Gold);
        c.Action(L.S("Открыть ARK в Steam"),30,531,268,50,()=>SteamFiles.Open("steam://nav/games/details/346110"),"external");
        c.Action(exists?L.S("Проверить и сжать"):L.S("Установить и сжать"),311,531,389,50,BeginWatching,"download",true);
    }
    void ConfirmStaged()
    {
        var c=Dialog(L.S("Скачивание со сжатием"),696,570);
        var cfg=Choice;
        c.T(L.S("Экспериментальный режим  ·  ")+branch.Id(),30,69,641,16,Gold,600);
        c.Para(L.F($"Лаунчер скачивает файлы из Steam и сжимает их по мере готовности. Прогноз — {Catalog.SimpleSize(cfg.Estimate)}. После проверки новая установка появится в библиотеке Steam."),30,112,635,105,15.5);
        c.Para(L.S("1. Выйди из клиента на ПК через Steam → Выход. Оставь мобильное приложение Steam открытым."),30,226,633,65);
        c.Para(L.S("2. Подтверди вход в ARK Lite через Steam Guard. Проверь имя устройства и регион. Никому не пересылай QR-код."),30,300,633,67);
        c.Para(L.S("3. После установки открой Steam на том же аккаунте. Для проверки, общих компонентов и обновлений может понадобиться ещё место."),30,373,633,83);
        c.T(library?.Root??L.S("Нет библиотеки"),30,487,286,15,Sub,500);
        c.Action(L.S("Продолжить с QR-кодом"),321,482,345,54,BeginStaged,"qr",true);
    }
}
