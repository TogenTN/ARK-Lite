namespace ArkLite;

// Aggregate present-to-present intervals from one process and the dominant swap chain.
// Do not mix windows or average the reciprocals of individual frame times.
internal sealed class FrameTimes(int pid)
{
    readonly Dictionary<string,(int Count,double Millis)> chains=new(StringComparer.OrdinalIgnoreCase);
    int process=-1,chain=-1,duration=-1;
    internal void Add(string line)
    {
        if(line.Length is 0 or >8192)return;
        var parts=line.Split(',');
        if(duration<0){
            process=Array.IndexOf(parts,"ProcessID");
            chain=Array.IndexOf(parts,"SwapChainAddress");
            duration=Array.IndexOf(parts,"MsBetweenPresents");
            return;
        }
        if(process<0||chain<0||parts.Length<=Math.Max(duration,Math.Max(process,chain))||
            !int.TryParse(parts[process],out int n)||n!=pid||
            !double.TryParse(parts[duration],NumberStyles.Float,CultureInfo.InvariantCulture,out double ms)||
            !double.IsFinite(ms)||ms is <=0 or >31000)return;
        string key=parts[chain];
        if(key.Length is <1 or >30||chains.Count>=64&&!chains.ContainsKey(key))return;
        var old=chains.GetValueOrDefault(key);
        chains[key]=(old.Count+1,old.Millis+ms);
    }
    internal double? Average()
    {
        var best=chains.Values.OrderByDescending(v=>v.Count).FirstOrDefault();
        if(best.Count<30||best.Millis<20000)return null;
        double fps=best.Count*1000d/best.Millis;
        return fps is >0 and <10000?fps:null;
    }
}

internal static class FrameMonitor
{
    internal const string Name="PresentMon-2.6.1-x64.exe";
    internal static readonly RemoteFile Package=new("https://github.com/GameTechDev/PresentMon/releases/download/v2.6.1/"+Name,
        980320,"809c339627136cb618b1c702a330045614d90bed42a9a4c74f0d817d8142845a");
    internal static string Folder(Installed game)=>Path.Combine(game.Lib.Work,"Benchmarks");
    internal static string Tool(Installed game)=>Path.Combine(Folder(game),Name);
    internal static bool Available(Installed game)
    {
        var path=Tool(game);
        if(!File.Exists(path))return false;
        try{
            PathRules.CheckNoLinks(path);
            using var stream=File.OpenRead(path);
            GitHubFiles.Verify(stream,Package.Hash,Package.Size);
            return true;
        }catch(Exception e)when(e is InvalidDataException or IOException or UnauthorizedAccessException){return false;}
    }
    internal static async Task Install(Installed game,Job job)
    {
        var path=Tool(game);
        PathRules.CheckNoLinks(path);
        if(Available(game))return;
        if(File.Exists(path))throw new IOException(L.S("Найден другой файл PresentMon. Проверь папку тестов.")+"\n"+Folder(game));
        Directory.CreateDirectory(Folder(game));
        await GitHubFiles.Download(Package,path,job);
    }
    internal static Process? GameProcess(Installed game)
    {
        string expected=Path.GetFullPath(Path.Combine(game.Lib.Game,Catalog.Exe));
        Process? result=null;
        foreach(var candidate in Process.GetProcessesByName("ShooterGame")){
            try{
                if(result==null&&string.Equals(candidate.MainModule?.FileName,expected,StringComparison.OrdinalIgnoreCase)&&!candidate.HasExited)
                    result=candidate;
            }catch(Exception e)when(e is InvalidOperationException or Win32Exception or NotSupportedException){}
            if(!ReferenceEquals(result,candidate))candidate.Dispose();
        }
        return result;
    }
    static async Task<double?> Capture(string path,int pid)
    {
        try{
            PathRules.CheckNoLinks(path);
            using var pinned=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            GitHubFiles.Verify(pinned,Package.Hash,Package.Size);
            var args=new ProcessStartInfo(path){WorkingDirectory=Path.GetDirectoryName(path)!,UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true};
            foreach(string value in new[]{"--process_id",pid.ToString(CultureInfo.InvariantCulture),"--v1_metrics","--output_stdout",
                "--no_console_stats","--session_name","ArkLite_"+Guid.NewGuid().ToString("N"),"--timed","30",
                "--terminate_after_timed","--terminate_on_proc_exit"})args.ArgumentList.Add(value);
            using var monitor=Process.Start(args);
            if(monitor==null)return null;
            monitor.StandardInput.Close();
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(45));
            try{
                var frames=new FrameTimes(pid);
                var errors=monitor.StandardError.BaseStream.CopyToAsync(Stream.Null,deadline.Token);
                while(await monitor.StandardOutput.ReadLineAsync(deadline.Token) is {} line)frames.Add(line);
                await monitor.WaitForExitAsync(deadline.Token);
                await errors;
                return monitor.ExitCode==0?frames.Average():null;
            }finally{
                if(!monitor.HasExited)monitor.Kill();
            }
        }catch(Exception e)when(e is IOException or Win32Exception or UnauthorizedAccessException or InvalidOperationException or InvalidDataException or OperationCanceledException){
            return null;
        }
    }
    internal static async Task<(long Peak,double? Fps)> Record(Installed game,Process process,bool fps,Job job)
    {
        job.Token.ThrowIfCancellationRequested();
        var counter=fps?Capture(Tool(game),process.Id):Task.FromResult<double?>(null);
        var timer=Stopwatch.StartNew();
        long peak=0;
        while(timer.Elapsed.TotalSeconds<30){
            job.Token.ThrowIfCancellationRequested();
            process.Refresh();
            if(process.HasExited)throw new IOException(L.S("ARK закрылась до конца замера."));
            peak=Math.Max(peak,process.WorkingSet64);
            job.Report(new(L.S("Замер в игре"),L.S("Оставайся в игре 30 секунд."),(int)timer.Elapsed.TotalSeconds,30,Unit:ProgressUnit.Seconds,SecondsLeft:30-timer.Elapsed.TotalSeconds,SampleRam:peak));
            await Task.Delay(250,job.Token);
        }
        double? average=await counter.WaitAsync(job.Token);
        return (peak,average);
    }
}
