using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
namespace ArkLite;

internal sealed record LocalServer(int Pid,long StartUtc,string Exe)
{
    internal static LocalServer? Find(string root)
    {
        var path=GameSettings.Exe(root);var found=new List<LocalServer>();
        foreach(var p in Process.GetProcessesByName("ShooterGameServer"))using(p){
            try{if(string.Equals(p.MainModule?.FileName,path,StringComparison.OrdinalIgnoreCase))found.Add(new(p.Id,p.StartTime.ToUniversalTime().Ticks,path));}
            catch(Exception ex)when(ex is Win32Exception or InvalidOperationException or NotSupportedException){}
        }
        if(found.Count>1)throw new IOException(L.S("Из этой папки работает несколько серверов. Для управления оставь один."));
        return found.SingleOrDefault();
    }
    internal Process Open()
    {
        var p=Process.GetProcessById(Pid);
        try{
            if(p.StartTime.ToUniversalTime().Ticks!=StartUtc||!string.Equals(p.MainModule?.FileName,Exe,StringComparison.OrdinalIgnoreCase))
                throw new IOException(L.S("Сервер уже сменился. Обнови статус."));
            return p;
        }catch{p.Dispose();throw;}
    }
    internal static void Preflight(string root,ServerPlan config,LocalServer? restarting=null)
    {
        var path=GameSettings.Exe(root);
        PathRules.RequireNtfs(root);PathRules.CheckNoLinks(path);
        if(!File.Exists(path))throw new IOException(L.S("Не найден ShooterGameServer.exe. Выбери папку сервера."));
        if(restarting!=null){
            if(!string.Equals(restarting.Exe,path,StringComparison.OrdinalIgnoreCase))throw new IOException(L.S("Выбран другой сервер."));
            using var current=restarting.Open();
            var processes=Process.GetProcessesByName("ShooterGameServer");
            try{if(processes.Length!=1||processes[0].Id!=restarting.Pid)throw new IOException(L.S("Состояние серверов изменилось. Обнови статус."));}
            finally{foreach(var p in processes)p.Dispose();}
        }else if(SteamFiles.Running("ShooterGameServer"))throw new IOException(L.S("Сервер уже запущен. Второй экземпляр не создаётся."));
        config.Checked();
        if(config.RatesUnconfirmed)throw new IOException(L.S("В настройках были неизвестные множители. Открой «Рейты и разведение», проверь значения и сохрани их."));
        if(config.HasSensitive&&!GameSettings.AdminConfigured(root))throw new IOException(L.S("В батнике есть пароль администратора. Задай его локально в настройках защиты."));
        if(config.RequiresJoinSecret&&!GameSettings.JoinConfigured(root))throw new IOException(L.S("В батнике был пароль входа. Укажи его локально в настройках защиты."));
        Recovery.CheckServerWorld(root,config);
        if(GameSettings.RconOn(root)&&!GameSettings.AdminConfigured(root))throw new IOException(L.S("У включённой консоли нет пароля администратора. Проверь раздел «Защита»."));
    }
    internal static LocalServer Launch(string root,ServerPlan config)
    {
        Preflight(root,config);
        var path=GameSettings.Exe(root);
        var start=new ProcessStartInfo(path){WorkingDirectory=Path.GetDirectoryName(path)!,UseShellExecute=false,CreateNoWindow=false};
        foreach(string arg in config.Arguments())start.ArgumentList.Add(arg);
        using var server=Process.Start(start)??throw new IOException(L.S("Не удалось запустить сервер."));
        return new(server.Id,server.StartTime.ToUniversalTime().Ticks,path);
    }
    internal static string[] Log(string root)
    {
        var path=Path.Combine(GameSettings.Saved(root),"Logs","ShooterGame.log");PathRules.CheckNoLinks(path);
        if(!File.Exists(path))return [];
        using var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        f.Position=Math.Max(0,f.Length-65536);
        byte[] b=new byte[65536];int n=f.Read(b);
        var raw=Encoding.UTF8.GetString(b,0,n);
        return raw.Split('\n').Where(s=>!string.IsNullOrWhiteSpace(s)&&
            !Regex.IsMatch(s,@"(?i)password|adminpass|secret|token|key=|commandline|authorization|command line|logrcon|serverpassword|loginid|passwd"))
            .TakeLast(65).Select(s=>Verified.Visible(s,260)).ToArray();
    }
}
// Only the selected local instance. Administrator credentials never enter an invitation or command line.
internal static class ConsoleRcon
{
    [DllImport("iphlpapi.dll",SetLastError=true)]
    static extern uint GetExtendedTcpTable(IntPtr table,ref int bytes,bool order,int af,int tableClass,uint reserved);
    internal static bool OwnsPort(int port,int pid)
    {
        int size=0;GetExtendedTcpTable(IntPtr.Zero,ref size,false,2,3,0);
        if(size<4||size>16*1024*1024)return false;
        IntPtr mem=Marshal.AllocHGlobal(size);
        try{
            if(GetExtendedTcpTable(mem,ref size,false,2,3,0)!=0)return false;
            int count=Marshal.ReadInt32(mem);
            if(count<0||count>(size-4)/24)return false;
            for(int k=0;k<count;k++){
                IntPtr row=mem+4+k*24;
                int address=Marshal.ReadInt32(row,4);
                int p=BinaryPrimitives.ReverseEndianness((ushort)Marshal.ReadInt32(row,8));
                if(p==port&&(address==0||address==0x0100007F)&&Marshal.ReadInt32(row,20)==pid)return true;
            }
            return false;
        }finally{Marshal.FreeHGlobal(mem);}
    }
    internal static string Allowed(string command,bool stopping=false,bool panel=false)
    {
        string message=command.Trim();
        if(message.Length is 0 or >320||message.Any(c=>char.IsControl(c)||c is ';' or '|' or '&' or '\u0060'))throw new InvalidDataException(L.S("Недопустимая команда."));
        if(panel&&ServerMenu.Permitted(message))return message;
        string[] permitted=["ListPlayers","SaveWorld","GetGameLog","GetChat"];
        if((stopping&&message=="DoExit")||permitted.Contains(message,StringComparer.OrdinalIgnoreCase)||
            message.StartsWith("Broadcast ",StringComparison.OrdinalIgnoreCase)||message.StartsWith("ServerChat ",StringComparison.OrdinalIgnoreCase))return message;
        throw new InvalidDataException(L.S("Доступны ListPlayers, SaveWorld, GetChat, GetGameLog, Broadcast и ServerChat. Для завершения есть отдельная кнопка."));
    }
    static async Task Write(NetworkStream s,int id,int type,string text,CancellationToken ct)
    {
        int n=Encoding.UTF8.GetByteCount(text);if(n>3800)throw new InvalidDataException(L.S("Сообщение слишком длинное."));
        byte[] packet=new byte[14+n];
        BinaryPrimitives.WriteInt32LittleEndian(packet,n+10);
        BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(4),id);
        BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(8),type);
        Encoding.UTF8.GetBytes(text,packet.AsSpan(12));
        try{await s.WriteAsync(packet,ct);}finally{CryptographicOperations.ZeroMemory(packet);}
    }
    static async Task<(int Id,int Type,string Body)> Read(NetworkStream s,CancellationToken ct){
        byte[] b=new byte[4];await s.ReadExactlyAsync(b,ct);
        int n=BinaryPrimitives.ReadInt32LittleEndian(b);
        if(n<10||n>1048576)throw new InvalidDataException(L.S("Неизвестная длина ответа RCON."));
        byte[] data=new byte[n];await s.ReadExactlyAsync(data,ct);
        if(data[^1]!=0||data[^2]!=0)throw new InvalidDataException(L.S("Неизвестный ответ RCON."));
        return (BinaryPrimitives.ReadInt32LittleEndian(data),BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4)),Encoding.UTF8.GetString(data,8,n-10));
    }
    internal static async Task<string> Exchange(NetworkStream stream,string secret,string command,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(secret)||secret.Length>256||secret.Any(char.IsControl))throw new InvalidDataException(L.S("Нужен пароль RCON этого локального сервера."));
        await Write(stream,101,3,secret,ct);var auth=await Read(stream,ct);
        if(auth.Type==0)auth=await Read(stream,ct);
        if(auth.Id!=101||auth.Type!=2)throw new IOException(L.S("Сервер не подтвердил вход RCON."));
        await Write(stream,102,2,command,ct);
        try{
            var result=await Read(stream,ct);
            if(result.Id!=102||result.Type!=0)throw new IOException(L.S("Неожиданный ответ сервера."));
            return string.Join('\n',result.Body.Replace(secret,"••••",StringComparison.Ordinal).Split('\n')
                .Where(l=>!Regex.IsMatch(l,"(?i)password|token|authorization|secret|key=")).Take(120).Select(l=>Verified.Visible(l,300)));
        }catch(EndOfStreamException)when(command=="DoExit"){return "";}
    }
    internal static async Task<string> Send(LocalServer server,int port,string password,string command,CancellationToken token,bool closing=false,bool panel=false)
    {
        var clean=Allowed(command,closing,panel);
        using var process=server.Open();
        if(!OwnsPort(port,process.Id))throw new IOException(L.S("Этот локальный сервер не слушает указанный порт RCON. Проверь настройки или дождись запуска."));
        using var socket=new TcpClient(AddressFamily.InterNetwork);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);timeout.CancelAfter(clean.Equals("SaveWorld",StringComparison.OrdinalIgnoreCase)?90000:12000);
        try{
            await socket.ConnectAsync(IPAddress.Loopback,port,timeout.Token);
            if(process.HasExited||!OwnsPort(port,server.Pid))throw new IOException(L.S("Локальный сервер уже остановлен."));
            return await Exchange(socket.GetStream(),password,clean,timeout.Token);
        }catch(OperationCanceledException)when(!token.IsCancellationRequested){throw new IOException(L.S("Истекло время ожидания ответа RCON. Проверь сервер перед повтором команды."));}
        catch(SocketException){throw new IOException(L.S("Нет соединения с RCON на этом компьютере."));}
    }
}
internal static class HostActions
{
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool AttachConsole(uint pid);
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool FreeConsole();
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool SetConsoleCtrlHandler(IntPtr handler,bool add);
    [DllImport("kernel32.dll",SetLastError=true)]static extern uint GetConsoleProcessList([Out]uint[] values,uint count);
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool GenerateConsoleCtrlEvent(uint command,uint group);
    static readonly object session=new();
    static void Signal(LocalServer local,LocalServer? ours)
    {
        if(local!=ours)throw new IOException(L.S("Для сервера, открытого вне ARK Lite, используй RCON или его собственное окно."));
        lock(session){
            using var process=local.Open();
            if(!AttachConsole((uint)local.Pid)){
                // ASA can own a UE log window without a Windows console. Request a normal
                // close only on the exact process launched here. Never kill a server.
                if(process.HasExited)return;
                if(Path.GetFileName(local.Exe).Equals("ArkAscendedServer.exe",StringComparison.OrdinalIgnoreCase)
                    &&process.MainWindowHandle!=IntPtr.Zero&&process.CloseMainWindow())return;
                throw new IOException(L.S("У сервера нет отдельной консоли. Останови его через RCON или штатное окно."));
            }
            try{
                uint[] members=new uint[8];uint n=GetConsoleProcessList(members,(uint)members.Length);
                if(n!=2||!members.Contains((uint)local.Pid)||!members.Contains((uint)Environment.ProcessId)||process.HasExited)
                    throw new IOException(L.S("Консоль используется другой программой. Останови сервер из его окна."));
                if(!SetConsoleCtrlHandler(IntPtr.Zero,true)||!GenerateConsoleCtrlEvent(0,0))throw new IOException(L.S("Не получилось отправить сигнал закрытия."));
                Thread.Sleep(300);
            }finally{FreeConsole();}
        }
    }
    internal static async Task Stop(LocalServer host,LocalServer? ours,int port,string password,Job job,string? worldPath=null)
    {
        using var process=host.Open();
        if(password.Length!=0){
            job.Report(new(L.S("Сохраняю мир"),L.S("Ожидаю ответ локальной консоли.")),true);
            if(worldPath==null)throw new InvalidDataException(L.S("Проверь путь к сохранению мира."));
            await WorldWrite.SaveThenExit(worldPath,
                ct=>ConsoleRcon.Send(host,port,password,"SaveWorld",ct),
                ct=>ConsoleRcon.Send(host,port,password,"DoExit",ct,true),
                ()=>job.Report(new(L.S("Сохраняю мир"),L.S("Жду, пока сервер закончит запись мира на диск.")),true),job.Token);
        }else Signal(host,ours);
        job.Report(new(L.S("Останавливаю сервер"),L.S("Дожидаюсь штатного выхода. Принудительного завершения не будет.")),true);
        await process.WaitForExitAsync(job.Token).WaitAsync(TimeSpan.FromSeconds(120),job.Token);
    }
}
