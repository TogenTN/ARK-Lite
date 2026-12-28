using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ArkLite;
internal static partial class Program
{
    static IEnumerable<T> Children<T>(DependencyObject root) where T:DependencyObject
    {
        if(root is T item)yield return item;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
            foreach(var part in Children<T>(VisualTreeHelper.GetChild(root,i)))yield return part;
    }
    static void ExerciseScreen()
    {
        var app=ArkLite.Program.CreateApp();
        var ui=new Launcher(true);
        void Layout(){
            ui.Page.Measure(new Size(Ui.W,Ui.H));ui.Page.Arrange(new Rect(0,0,Ui.W,Ui.H));ui.Page.UpdateLayout();
        }
        void Click(string caption){
            Layout();
            var btn=Children<Button>(ui.Page).FirstOrDefault(b=>(string)b.Tag==caption&&b.IsEnabled);
            Assert(btn!=null,"button shown "+caption);
            btn!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        bool Has(string part){
            Layout();
            return Children<TextBlock>(ui.Page).Any(t=>t.Text.Contains(part));
        }
        ui.Example(0);
        Assert(Has("55,1")&&Has("41,4")&&!Has("Снять сжатие"),"initial size");
        Click("Щадящий режим");Click("Настройки");Assert(Has("Вкл."),"quiet preset active");
        Click("Щадящая обработка");Assert(Has("Выкл."),"quiet preset disabled");
        Click("Тираннозавр");Click("Готово");Click("Сменить фон");
        Click("Как это работает");Assert(Has("Как пользоваться"),"contextual help");Click("Понятно");
        Click("Выбрать карты");Click("Все бесплатные");Click("Применить");Assert(Has("ещё 6"),"six free map depots");
        Click("Изменить набор карт");Click("Только база");Click("Применить");Assert(Has("55,1"),"base selected again");
        Click("Выбрать карты");Assert(!Children<Button>(ui.Page).Any(b=>(string)b.Tag=="Aquatica"),"old branch");
        Click("Ragnarok");Click("Применить");Assert(Has("The Island  +  Ragnarok")&&Has("62 ГиБ"),"Ragnarok");
        Click("Быстрый");Assert(Has("86,2"),"fast adds up");
        Click("Основная");Click("Выбрать карты");Click("Aquatica");Click("Применить");
        Assert(Has("The Island  +  Ragnarok  +  Aquatica"),"available current map");
        Click("Pre-Aquatica");Assert(!Has("  +  Aquatica"),"remove unsupported map");
        Click("По частям");Assert(Has("QR-коду"),"staged text");
        Click("Загрузить по частям");Assert(Has("Выйди из клиента"),"QR prompt");
        Click("Закрыть");Click("Через Steam");Click("Установить через Steam");Assert(Has("Отметь дополнения"),"steam route");
        Click("Закрыть");Click("Справка");Click("О программе и лицензии");Click("Лицензии");
        Assert(Children<TextBox>(ui.Page).Any(x=>x.Text.Contains("GNU LESSER GENERAL PUBLIC LICENSE")),"licence in app");
        ui.Example(2);Assert(Has("Играть")&&Has("Проверить файлы"),"existing installation");
        Click("Карты и версия");Assert(Has("Настроить в Steam"),"existing game mode");
        Click("По частям");Click("Загрузить по частям");Assert(Has("Игра уже найдена"),"guard installed");
        ui.Example(6);Assert(Has("23,5 МиБ/с")&&Has("13 мин")&&Has("36,3 ГиБ"),"ETA, network and savings");
        ui.Example(9);Assert(Has("143,5")&&Has("10 DLC"),"large library");
        ui.Example(10);Assert(Has("Последнее измерение"),"last measurement");
        ui.Example(11);Assert(Has("Aquatica")&&Has("Все бесплатные"),"public branch plus all maps");
        ui.Example(12);Assert(Has("18 МиБ/с")&&Has("Показать ARK в Steam")&&!Has("Продолжить"),"client only controls");
        TextBox Field(string label){
            Layout();return Children<TextBox>(ui.Page).Single(x=>System.Windows.Automation.AutomationProperties.GetName(x)==label);
        }
        ui.Example(0);Click("Умный");Assert(Has("59,6"),"smart base estimate");
        Click("Справка");Click("Новое в 2.3");Assert(Has("Что умеет ARK"),"new help");Click("Понятно");
        Click("Вместе");Click("Все серверы");Assert(Has("Создать приглашение"),"empty together");
        ui.Example(14);Click("Играть с другом");Assert(Has("open ark.example.org:7779"),"copy console join command");Click("Отмена");
        Click("Моды для игры");Assert(Has("Набор друга"),"friend mods");Click("Мод 731604991");Assert(Has("Steam ID 731604991"),"inspect workshop item");Click("Назад");Click("Закрыть");
        Click("Избранное");Click("Каталог Steam");Assert(Has("Каталог по QR-коду"),"directory opt in");Click("Каталог по QR-коду");Assert(Has("Продолжить с QR"),"no automatic login");Click("Назад");Click("Закрыть");
        Click("Изменить");Field("IPv4 или DNS для подключения").Text="bad host";Click("Добавить в избранное");Assert(Has("формате IPv4")&&Field("Название").Text=="Остров друзей","invalid address retains fields");
        Field("IPv4 или DNS для подключения").Text="new.example.org";Click("Добавить в избранное");Assert(Has("new.example.org:27016"),"favorite edited");
        Click("Подготовить игру");Click("Перейти к установке");Assert(Has("Настроить в Steam"),"transfer install selection");
        ui.Example(15);Assert(Has("Процесс не запущен"),"stopped host");
        Click("Запустить сервер");Assert(Has("Применить и запустить"),"start confirmation");Click("Отмена");
        Click("Миры и батники");Assert(Has("Start_TheIsland.bat"),"bat list");Click("Новый профиль");Assert(Field("Порт игры").Text=="7777","server default port");
        Field("Порт игры").Text="99999";Click("Сохранить профиль");Assert(Has("Порт должен"),"invalid port");
        Field("Порт игры").Text="7781";Click("Сохранить профиль");Assert(Has("7781"),"save host profile");
        Click("Настройки сервера");Click("Отмена");Click("Рейты и разведение");Click("По 1×");Click("Сохранить рейты");Assert(Has("Опыт ×1"),"rates");
        Click("Защита");Assert(Children<PasswordBox>(ui.Page).Count()==2,"password fields");Click("Отмена");
        Click("Консоль и игроки");Assert(Has("Сохранить мир"),"RCON offered");Click("Закрыть консоль");
        Click("Профиль для друга");Assert(Has("Сохранить .arklite"),"export");Click("Отмена");
        ui.Example(28);Click("Перезапуск");Assert(Has("Перезапустить сервер?"),"restart confirmation");Click("Отмена");Click("Остановить");Assert(Has("Остановить сервер?"),"stop confirmation");Click("Отмена");
        Click("Инструменты");Click("Подробнее");Assert(Has("Мониторинг"),"live metrics");Click("Закрыть");
        Click("Графика и FPS");Click("Больше FPS");Assert(Has("75%"),"low preset");Click("Качество");Click("Закрыть");
        Click("Моды Steam");Click("Моды сервера");Field("Список модов").Text="5, 4, 1";Click("Сохранить набор");Assert(Has("3 модов")&&Has("Workshop 5"),"edit workshop order");Click("Закрыть");
        Click("Сохранения");Click("Копии каждые 30 минут");Assert(Has("Включить автокопии?"),"auto confirmation");Click("Включить");Click("Копии каждые 30 минут");Assert(!Has("Включить автокопии?"),"disable autos");Click("Готово");
        Click("Очистка диска");Assert(Has("14 дней"),"cleanup preview");Click("Карты");Assert(Has("Установленные карты"),"map use");Click("Назад");
        Click("Steam Lite");Assert(Has("Пример игры"),"other games");Click("Закрыть список");
        Click("Настройки");Click("Лёд");Assert(Ui.Accent==1,"blue palette");Click("Янтарь");Assert(Ui.Accent==2,"amber palette");Click("Звуки интерфейса");Click("Плавные переходы");Click("Готово");
        ui.Example(34);
        Assert(Has("239 ГБ") && Has("Экономия 226,4 ГБ · 48,6%") && Has("вход в Steam не нужен"), "simple disk summary");
        Assert(!Has("ГиБ") && !Has("МиБ") && !Has("AUTO") && !Has("XPRESS"), "no technical units on home");
        Click("Когда нужен вход?");Assert(Has("каталога серверов") && Has("игры и DLC"),"all QR entry points explained");
        Click("Понятно");Click("Измерить папку");
        Assert(Has("242 ГБ") && Has("226,4 ГБ") && Has("48,3%") && Has("Файлы не изменялись"),"folder measurement preview");
        Click("Готово");Click("Мой сервер");Assert(Has("Для сервера вход не нужен")&&Has("Запустить и играть")&&Has("Скачать Radmin VPN")&&!Has("Порт RCON"),"simple host");
        Click("Как настроить");Assert(Has("Войдите в одну сеть"),"Radmin help");Click("Обновить статус");
        Click("Пригласить друга");Click("Скопировать приглашение");Assert(Has("Код скопирован"),"simple invite");
        Field("Адрес хоста в Radmin VPN или локальной сети").Text="bad host";Click("Команда для консоли");
        Assert(Has("формате IPv4"),"invalid host validation");Click("Закрыть");
        Click("Запустить и играть");Assert(Has("Запустить и запомнить")&&Has("ShooterGameServer.exe")&&Has("другим игрокам"),"quick start review");
        Click("Защита");Assert(Children<PasswordBox>(ui.Page).Count()==2,"privacy link");Click("Отмена");
        Click("Рейты");Assert(Children<Slider>(ui.Page).Count()==6,"real WPF sliders");
        Click("Комфорт");Assert(Field("Опыт").Text=="2"&&Field("Приручение").Text=="3","comfortable preset");
        var xpSlider=Children<Slider>(ui.Page).First();
        xpSlider.Value=4.5;
        Assert(Rates.Parse(Field("Опыт").Text)==4.5m,"slider to field");
        Field("Опыт").Text="2,75";Assert(Math.Abs(xpSlider.Value-2.75)<.0001,"field to slider");
        Click("Мир");Field("Сложность").Text="3";Click("Разведение");
        Assert(Has("Допустимо")&&Field("Сложность").Text=="3","rejected range without losing input");
        Field("Сложность").Text="0,8";Click("Уровни дино");Assert(Rates.Parse(Field("Здоровье").Text)==.2m,"tamed health defaults");
        Field("Здоровье").Text="0,24";Click("Уровни игрока");Field("Вес").Text="8";
        Click("Бонусы одиночной игры");Assert(Has("дополнительно"),"singleplayer warning");
        Click("Основные");Assert(Rates.Parse(Field("Опыт").Text)==2.75m,"draft retained on tab switch");
        Click("Сохранить рейты");Click("Рейты");Click("Уровни игрока");Assert(Rates.Parse(Field("Вес").Text)==8m,"profile keeps edited rates");Click("Отмена");
        Click("Все параметры");Assert(Has("Консоль и игроки"),"advanced server features available");
        Click("Моя игра");Click("К другу");
        Field("Код друга, приглашение или адрес").Text="bad host";Click("Подключиться");Assert(Has("формате IPv4"),"entry stays after error");
        Field("Код друга, приглашение или адрес").Text="Остров друзей";Click("Подключиться");Assert(Has("open ark.example.org:7779"),"saved name to game port");Click("Отмена");
        Field("Код друга, приглашение или адрес").Text=PlayAddress.Invite(Together.Create("192.0.2.9") with {Name="Demo",GamePort=7799,QueryPort=27019});
        Click("Подключиться");Assert(Has("192.0.2.9:27019")&&Has("open 192.0.2.9:7799"),"both ports visible");Click("Подключиться");Click("Избранное");Assert(Has("Demo"),"remember after join");
        Click("Моя игра");Click("Все параметры");Assert(Has("Снять сжатие"),"maintenance retained");
        ui.Example(37);Assert(Has("вход в Steam не нужен") && !Has("ГиБ") && !Has("МиБ"),"simple installation");Click("По частям");Assert(Has("Экспериментальная загрузка") && Has("Загрузить по частям"),"simple install staged");Click("Все параметры");Assert(Has("Щадящий режим"),"advanced install retained");
        ui.Example(42);Assert(Has("51,4%")||Has("51.4%"),"cumulative progress");
        Click("В фон");Click("Сервер");Click("Рейты");Click("Отмена");Click("Вместе");Click("Показать прогресс");
        Assert(Has("До запуска уже обработано")&&Has("Остановить сжатие"),"return to active job");
        Click("В фон");Click("Сервер");Click("Запустить и играть");Assert(Has("Остановить сжатие")&&!Has("Запустить и запомнить"),"cannot start while packing");
        ui.Example(51);Assert(Has("Продолжить сжатие"),"resume on home");
        ui.Example(50);Assert(Has("Адаптер не найден")&&Has("Скачать Radmin VPN"),"missing adapter");
        ui.Example(36);Click("Мой код и друзья");
        Click("Включить друзей");Assert(Has("Введи имя"),"name required");
        Field("Твоё имя для друзей").Text="Тест 17";Click("Включить друзей");
        Assert(Has("Добавь первого друга")&&Has("Тест 17"),"opt-in with alias");
        Click("Мой код");Assert(Has("10 минут")&&Has("AF2-"),"display private friend code");
        Click("Копировать код");Assert(Has("Скопировано"),"preview copy callback");
        Click("Отозвать код");Click("Добавить друга");
        Field("Код друга").Text="AF2-fake";Click("Отправить заявку");Assert(Has("34 символа"),"invalid code hint");
        Field("Код друга").Text=FriendCode.Create(System.Net.IPAddress.Parse("192.0.2.29")).Encode();
        Click("Отправить заявку");Assert(Has("Жду ответа"),"real offer through fake transport");
        Click("Отменить заявку");Assert(Has("Заявка отменена"),"withdraw");
        Click("Настройки друзей");Click("Показывать мой сервер");Click("Сохранить");
        Click("Настройки друзей");Click("Выключить видимость");Assert(Has("Мой код и друзья"),"opt-out");
        ui.Example(36);
        string input=FriendCode.Create(System.Net.IPAddress.Parse("192.0.2.86")).Encode();
        Field("Код друга, приглашение или адрес").Text=input;Click("Добавить друга");
        Field("Твоё имя для друзей").Text="Test";Click("Включить друзей");
        Assert(Field("Код друга").Text==input,"pasted code survives explicit activation");
        Click("Отправить заявку");Click("Отменить заявку");Click("Закрыть");
        Assert(Field("Код друга, приглашение или адрес").Text=="","clear private invite after request");
        ui.Example(57);Assert(Has("Tara")&&Has("Новая заявка"),"incoming request");
        Click("Отклонить");Assert(Has("Заявка отклонена")&&!Has("Tara"),"decline");
        ui.Example(57);Click("Принять");Assert(Has("Друг добавлен")&&Has("Tara"),"accept");
        ui.Example(52);Assert(Has("Играет в ARK")&&Has("В сети 3 из 4"),"contact overview");
        Click("Все друзья");Assert(Has("Был в сети"),"last active");
        Click("Sky");Click("Войти в мир");Assert(Has("open 192.0.2.19:7779")&&Has("192.0.2.19:27016"),"contact to Steam review");Click("Отмена");
        Click("Raptor");Click("Удалить друга");Assert(Has("Удалить друга?"),"delete confirmation");Click("Удалить друга");
        Assert(!Has("Raptor")&&Has("В сети 2 из 3"),"deleted");
        ui.Example(59);Assert(Has("Нет связи с Radmin VPN"),"adapter missing");Click("Как настроить");
        Assert(Has("Войдите в одну сеть"),"friend VPN guidance");
        ui.Example(63);Assert(Has("Видимость выключена")&&Has("Raptor"),"list without broadcasting");
        Click("Raptor");Click("Удалить друга");Click("Удалить друга");Assert(!Has("Raptor"),"offline removal");
        ui.Example(59);Assert(!Children<Button>(ui.Page).Any(b=>b.IsEnabled&&(string)b.Tag=="Мой код"),"creation requires VPN");
        ui.Example(64);Assert(Has("AF2-")&&Has("ARK1/"),"invite type help");
        ui.Example(65);Assert(Has("Полное сжатие")&&Has("Быстрый")&&!Has("XPRESS4K"),"full selected");
        Click("Экспресс");Assert(Has("Больше файлов")&&Has("664")&&Has("Пропустим")&&!Has("МиБ"),"express count at 2 MiB");
        Click("Крупные файлы");Assert(Has("224"),"express count at 8 MiB");
        Click("Самые крупные");Assert(Has("72"),"express count at 32 MiB");
        Click("Полное сжатие");Assert(Has("Начать сжатие"),"full still available");
        Click("Экспресс");Click("Назад");Assert(Has("Проверить и сжать"),"back without writes");
        ui.Example(68);Assert(Has("224")&&Has("Запустить экспресс"),"remember 8 MiB cutoff when resuming");
        ui.Example(69);Click("Самые крупные");
        Assert(Has("Таких файлов не осталось")&&!Children<Button>(ui.Page).Any(x=>(string)x.Tag=="Запустить экспресс"&&x.IsEnabled),"empty pass blocked");
        Click("Больше файлов");Assert(Has("440")&&Children<Button>(ui.Page).Any(x=>(string)x.Tag=="Запустить экспресс"&&x.IsEnabled),"smaller alternative");
        ui.Example(66);var target=Field("Освободить ещё, ГБ");
        target.Text="ошибка";Assert(Has("Введи объём")&&!Children<Button>(ui.Page).Any(b=>(string)b.Tag=="Запустить экспресс"&&b.IsEnabled),"block invalid goal");
        target.Text="100";Assert(Has("Уменьши цель"),"unreachable goal");
        target.Text="1,25";Assert(Has("Остановлюсь после файла"),"goal valid");
        ui.Example(70);Click("Папки карт");Assert(Has("Lost Island")&&Has("Genesis 2"),"actual map breakdown");
        ui.Example(72);Click("Я готов");Assert(Has("Выйти из лобби"),"opt into lobby");Click("Выйти из лобби");
        Assert(Has("Я готов")&&Has("Не хватает модов — 1"),"opt out while viewing status");
        ui.Example(73);Click("Моды Steam");Assert(Has("Установлено 2 из 3")&&Has("1609138312"),"only missing mods");
        Click("Обновить");Click("Назад");Click("Выбрать набор");Assert(Has("Готовлюсь"),"missing mods before accepting");
        ui.Example(75);Assert(Has("Начать дождь")&&Has("12:00")&&Has("Отключить игрока"),"local server admin panel");
        Click("Консоль и игроки");Click("Управление миром");Assert(Has("Обновить игроков"),"return to panel");
        ui.Example(76);Click("Сохранения и копии");Assert(Has("Восстановить"),"world recovery shortcut");
        ui.Example(77);Click("Карточка PNG");Assert(Has("Сохранить PNG"),"share without uploading");
        Click("Назад");Click("Замер до");Click("Продолжить");Click("Замер FPS");Click("Подготовить тест");
        Assert(Has("Начать отсчёт")&&Has("Ctrl + Shift + F8"),"timing controls");
        ui.Example(84);Click("Обновления ARK Lite");Click("Проверять при запуске");Click("Назад");Assert(Has("Настройки лаунчера"),"update controls");
        Console.WriteLine("PASS "+checks+" launcher UI assertions.");
        app.Shutdown();
    }
}
