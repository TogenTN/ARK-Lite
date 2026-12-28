using System.Windows;
using System.Windows.Interop;
namespace ArkLite;

internal sealed record BenchSample(string Map,string Branch,uint Build,string Version,string Graphics,string Mods,DateTime When,
    double LoadSeconds,long PeakRam,long Disk,double? Fps,bool WantedFps)
{
    internal bool Valid=>Worlds.Find(Map)!=null&&Build>0&&Branch is "public" or "preaquatica"&&
        Graphics is {Length:0 or 64}&&Mods is {Length:64}&&Version is {Length:<=22}&&
        LoadSeconds is >=0.5 and <=7200&&PeakRam>0&&Disk>0&&(Fps==null||Fps is >0 and <10000);
    internal static string ModSet(IEnumerable<ulong> mods)=>Convert.ToHexString(SHA256.HashData(
        Encoding.ASCII.GetBytes(string.Join(",",mods.Distinct().Order()))));
}
internal sealed record BenchPair(BenchSample? Before=null,BenchSample? After=null)
{
    internal bool Both=>Before!=null&&After!=null;
    internal bool Match=>Both&&Before!.Map==After!.Map&&Before.Branch==After.Branch&&Before.Build==After.Build&&
        Before.Version==After.Version&&Before.Graphics!=""&&Before.Graphics==After.Graphics&&Before.Mods==After.Mods;
    internal BenchPair Put(BenchSample sample,bool after)=>after?this with{After=sample}:this with{Before=sample};
    static string FilePath(Installed game)=>Path.Combine(FrameMonitor.Folder(game),"comparisons.json");
    internal static BenchPair Load(Installed game)
    {
        string path=FilePath(game);
        if(!File.Exists(path))return new();
        var pair=LocalStore.Read<BenchPair>(path,16384);
        return new(pair.Before?.Valid==true?pair.Before:null,pair.After?.Valid==true?pair.After:null);
    }
    internal void Save(Installed game)=>LocalStore.Save(FilePath(game),this);
}

// Register only the one shortcut, only during the two manual loading marks.
// The shortcut is accepted solely when the selected ARK process is foreground.
internal sealed class LoadShortcut:IDisposable
{
    [DllImport("user32.dll")]static extern bool RegisterHotKey(nint window,int id,uint modifiers,uint key);
    [DllImport("user32.dll")]static extern bool UnregisterHotKey(nint window,int id);
    [DllImport("user32.dll")]static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(nint window,out uint pid);
    const int Id=0x24A;
    readonly HwndSource target;
    readonly Action<uint> action;
    internal bool Active{get;private set;}
    internal LoadShortcut(Window window,Action<uint> fire)
    {
        target=HwndSource.FromHwnd(new WindowInteropHelper(window).Handle)!;
        action=fire;
        Active=RegisterHotKey(target.Handle,Id,0x4006,0x77); // Ctrl + Shift + F8, MOD_NOREPEAT
        if(Active)target.AddHook(Message);
    }
    nint Message(nint hwnd,int type,nint w,nint l,ref bool handled)
    {
        if(type==0x0312&&w==Id&&Active){
            handled=true;
            GetWindowThreadProcessId(GetForegroundWindow(),out var pid);
            target.Dispatcher.InvokeAsync(()=>{if(Active)action(pid);});
        }
        return 0;
    }
    public void Dispose()
    {
        if(!Active)return;
        Active=false;
        UnregisterHotKey(target.Handle,Id);
        target.RemoveHook(Message);
    }
}
