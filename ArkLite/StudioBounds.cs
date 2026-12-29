using System.Windows;
using System.Windows.Interop;

namespace ArkLite;

internal static class StudioBounds
{
    [StructLayout(LayoutKind.Sequential)]
    struct MonitorData
    {
        public int Size,X,Y,Right,Bottom,Left,Top,R,B,Flags;
    }
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr handle,uint flags);
    [DllImport("user32.dll",ExactSpelling=true)] static extern bool GetMonitorInfoW(IntPtr monitor,ref MonitorData data);
    internal static Rect Area(Window window,Rect fallback)
    {
        if(PresentationSource.FromVisual(window)?.CompositionTarget is not {} target)return fallback;
        var data=new MonitorData{Size=Marshal.SizeOf<MonitorData>()};
        if(!GetMonitorInfoW(MonitorFromWindow(new WindowInteropHelper(window).Handle,2),ref data))return fallback;
        var map=target.TransformFromDevice;
        return new Rect(map.Transform(new Point(data.Left,data.Top)),map.Transform(new Point(data.R,data.B)));
    }
}
