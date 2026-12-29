using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace ArkLite;

// One Shell icon shared by temporary reminders and minimize-to-tray.
internal sealed class AsaReminder(Window owner,Action show,Action menu):IDisposable
{
    const int Callback=0x8000+271;
    const uint Id=2399830;
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Notification
    {
        internal uint Size;
        internal IntPtr Window;
        internal uint Id,Flags,Message;
        internal IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]internal string Tip;
        internal uint State,Mask;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)]internal string Text;
        internal uint Timeout;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)]internal string Title;
        internal uint Type;
        internal Guid Guid;
        internal IntPtr Balloon;
    }
    [DllImport("shell32.dll",ExactSpelling=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    static extern bool Shell_NotifyIconW(uint command,ref Notification data);
    [DllImport("user32.dll",ExactSpelling=true)]
    static extern IntPtr LoadIconW(IntPtr module,IntPtr icon);
    readonly DispatcherTimer hide=new(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(55)};
    HwndSource? source;
    Notification data;
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern uint RegisterWindowMessageW(string value);
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern uint ExtractIconExW(string path,int index,IntPtr[]? large,IntPtr[] small,uint count);
    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr icon);
    uint restart;
    IntPtr native;
    bool pinned,added,ended;
    Action? notice;
    internal bool Pinned=>pinned;
    internal static string Shorten(string value,int max)
    {
        value=value.Replace('\0',' ').Replace('\r',' ').Replace('\n',' ');
        if(value.Length<=max)return value;
        return value[..(char.IsHighSurrogate(value[max-2])?max-2:max-1)]+"…";
    }
    IntPtr Handle(IntPtr window,int message,IntPtr param,IntPtr action,ref bool handled)
    {
        if(ended)return IntPtr.Zero;
        if(restart!=0&&message==restart){
            added=false;
            if(pinned)owner.Dispatcher.BeginInvoke(()=>{
                if(pinned&&!EnsureIcon()){pinned=false;show();}
            });
        }else if(message==Callback&&param.ToInt64()==Id){
            long code=action.ToInt64();
            if(code is 0x0202 or 0x0205 or 0x0405 or 0x0401){
                handled=true;
                var open=code==0x0405?notice:null;
                owner.Dispatcher.BeginInvoke(()=>{
                    if(ended||!owner.IsLoaded)return;
                    if(code==0x0205&&pinned){menu();return;}
                    Forget();
                    show();
                    open?.Invoke();
                });
            }
        }
        return IntPtr.Zero;
    }
    bool EnsureIcon()
    {
        if(ended||!owner.IsLoaded)return false;
        if(added)return true;
        try{
            if(source==null){
                var handle=new WindowInteropHelper(owner).Handle;
                source=HwndSource.FromHwnd(handle);
                if(source==null)return false;
                source.AddHook(Handle);
                restart=RegisterWindowMessageW("TaskbarCreated");
                var icons=new IntPtr[1];
                if(Environment.ProcessPath is string path&&ExtractIconExW(path,0,null,icons,1)==1)native=icons[0];
                data=new(){Size=(uint)Marshal.SizeOf<Notification>(),Window=handle,Id=Id,Flags=1|2|4,
                    Message=Callback,Icon=native!=IntPtr.Zero?native:LoadIconW(IntPtr.Zero,new IntPtr(32516)),
                    Tip="ARK Lite",Title="",Text=""};
            }
            data.Flags=1|2|4;
            return added=data.Icon!=IntPtr.Zero&&Shell_NotifyIconW(0,ref data);
        }catch(Exception e)when(e is InvalidOperationException or Win32Exception or DllNotFoundException or EntryPointNotFoundException){return false;}
    }
    internal bool Pin()
    {
        pinned=EnsureIcon();
        return pinned;
    }
    internal void Unpin(){pinned=false;Forget();}
    internal void Post(string title,string text,Action? open=null)
    {
        if(!owner.IsLoaded||owner.IsActive&&owner.WindowState!=WindowState.Minimized||!EnsureIcon())return;
        try{
            data.Flags=16;data.Type=1|16|128;
            data.Title=Shorten(title,63);data.Text=Shorten(text,255);
            if(!Shell_NotifyIconW(1,ref data)){Forget();return;}
            notice=open;
            hide.Stop();hide.Tick-=End;hide.Tick+=End;hide.Start();
        }catch(Exception e)when(e is InvalidOperationException or DllNotFoundException or EntryPointNotFoundException){Forget();}
    }
    void End(object? sender,EventArgs args)=>Forget();
    internal void Clear(){if(notice!=null)Forget();}
    void Forget()
    {
        hide.Stop();hide.Tick-=End;notice=null;
        if(added&&!pinned){
            try{Shell_NotifyIconW(2,ref data);}catch(Exception e)when(e is DllNotFoundException or EntryPointNotFoundException){}
            added=false;
        }
    }
    public void Dispose()
    {
        ended=true;Unpin();
        if(source is {IsDisposed:false})source.RemoveHook(Handle);
        source=null;
        if(native!=IntPtr.Zero){DestroyIcon(native);native=IntPtr.Zero;}
    }

}
