using System.Windows;
namespace ArkLite;
internal static class Program
{
    internal const string Instance=@"Local\ArkLite_346110_1";
    [STAThread]
    public static void Main(string[] args)
    {
        if(args is ["--finish-update"]){Environment.ExitCode=AppSwitch.Worker();return;}
        bool test=args.Length==1 && args[0]=="--self-check";
        try {
            if(test) {
                var application=CreateApp();
                var ui=new Launcher(true);
                for(int i=0;i<Launcher.ExampleCount;i++){
                    ui.Example(i);
                    var size=new Size(Ui.W,ui.Page.Height);
                    ui.Page.Measure(size);ui.Page.Arrange(new Rect(size));ui.Page.UpdateLayout();
                    var frame=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Ui.W,(int)ui.Page.Height,96,96,System.Windows.Media.PixelFormats.Pbgra32);
                    frame.Render(ui.Page);
                }
                L.Strict=true;
                if(L.All.Length!=5||L.Entries.Count<1138)throw new InvalidDataException();
                foreach(var language in L.All){
                    L.Select(language.Id);
                    foreach(int page in Enumerable.Range(0,Launcher.ExampleCount)){
                        ui.Example(page);var size=new Size(Ui.W,ui.Page.Height);
                        ui.Page.Measure(size);ui.Page.Arrange(new Rect(size));ui.Page.UpdateLayout();
                    }
                }
                _=SteamKit2.KeyValue.LoadFromString("\"check\" { \"value\" \"1\" }")??throw new InvalidDataException();
                _=QRCoder.PngByteQRCodeHelper.GetQRCode("ArkLite local test",QRCoder.QRCodeGenerator.ECCLevel.M,4);
                using var license=typeof(Launcher).Assembly.GetManifestResourceStream("ArkLite.License");
                if(license is not {Length:>1000})throw new InvalidDataException("Missing ARK Lite license.");
                if(typeof(Launcher).Assembly.GetManifestResourceStream("ArkLite.Notices") is not {Length:>30000})throw new InvalidDataException();
                application.Shutdown();return;
            }
            using var guard=new Mutex(true,Instance,out var fresh);
            if(!fresh){
                if(args is [LoginStart.Argument])return;
                if(Launcher.WakeExisting())return;
                MessageBox.Show(L.S("ARK Lite уже открыт. Переключись в окно лаунчера."),"ARK Lite");return;
            }
            var app=CreateApp();
            string? file=args.Length==1&&args[0].EndsWith(".arklite",StringComparison.OrdinalIgnoreCase)?Path.GetFullPath(args[0]):null;
            var window=new Launcher(false,file);
            app.DispatcherUnhandledException+=(_,e)=>{e.Handled=true;window.Fault(e.Exception);};
            app.Run(window);
        }catch(Exception e){
            if(test){Environment.ExitCode=20;return;}
            MessageBox.Show(L.S("Не удалось открыть ARK Lite.\n")+SafeError(e),"ARK Lite",MessageBoxButton.OK,MessageBoxImage.Warning);
        }
    }
    internal static Application CreateApp()
    {
        var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
        app.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("pack://application:,,,/ArkLite;component/Theme.xaml")});
        return app;
    }
    internal static string SafeError(Exception e)
    {
        if(e is AggregateException agg)e=agg.Flatten().InnerExceptions[0];
        if(e is UnauthorizedAccessException)return L.S("Windows не разрешила доступ. Выбери в Steam библиотеку с правом записи или проверь разрешения папки.");
        if(e is TimeoutException)return L.S("Steam не ответил вовремя. Проверь подключение и попробуй ещё раз.");
        if(e is OperationCanceledException)return L.S("Операция прервана. При необходимости продолжи её с теми же настройками.");
        if(e is System.Net.Http.HttpRequestException||e.GetType().Namespace?.StartsWith("SteamKit",StringComparison.Ordinal)==true)
            return L.S("Не удалось завершить запрос к Steam. Проверь сеть и доступ к игре или используй установку через клиент Steam.");
        if(e is DllNotFoundException or EntryPointNotFoundException)return L.S("Компонент сжатия Windows недоступен. Нужна Windows 10 или 11 x64 с NTFS.");
        if(e is IOException or Win32Exception or InvalidDataException or InvalidOperationException or ArgumentException){
            var message=e.Message;
            if(!message.Contains("://") && message.Length<460)return message;
        }
        return L.S("Произошла ошибка (")+e.GetType().Name+L.S("). Закрой игру, дождись завершения загрузок Steam и повтори попытку.");
    }
}
