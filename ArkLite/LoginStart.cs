using System.Runtime.InteropServices.ComTypes;

namespace ArkLite;

// One normal Windows Startup shortcut for the current user. Reading the setting never
// creates a shortcut or a directory, and Windows' own startup controls are left intact.
internal enum LoginState { Off,On,OtherVersion,Conflict,Unavailable }
internal sealed record LoginStatus(LoginState State,FileIdentity? Identity=null);

internal sealed class LoginStart(string folder,string exe)
{
    internal const string Argument="--startup";
    const string Marker="ARK Lite (Windows startup)";
    internal static LoginStart Current()=>new(
        Environment.GetFolderPath(Environment.SpecialFolder.Startup,Environment.SpecialFolderOption.DoNotVerify),
        Environment.ProcessPath??"");
    internal string Shortcut=>Path.Combine(folder,"ARK Lite.lnk");
    internal static bool Expected(Exception e)=>e is IOException or InvalidDataException or UnauthorizedAccessException
        or ArgumentException or InvalidOperationException or NotSupportedException or COMException or Win32Exception
        or System.Security.SecurityException;

    internal LoginStatus Read()
    {
        try {
            if(!Path.IsPathFullyQualified(folder)||!Path.IsPathFullyQualified(exe)||
               !Path.GetFileName(exe).Equals(VerifiedBundle.App,StringComparison.OrdinalIgnoreCase))
                return new(LoginState.Unavailable);
            PathRules.CheckNoLinks(Shortcut);
            if(Directory.Exists(Shortcut))return new(LoginState.Conflict);
            if(!File.Exists(Shortcut))return new(LoginState.Off);
            return Inspect(Shortcut);
        } catch(Exception e)when(Expected(e)){return new(LoginState.Unavailable);}
    }

    LoginStatus Inspect(string path)
    {
        using var locked=SingleFile.OpenStable(path,out var id);
        if(locked.Length is <76 or >1048576)return new(LoginState.Conflict,id);
        var link=(IShellLinkW)new ShellLink();
        try{
            // Get the stored target. Do not resolve, run or follow a stale shortcut.
            ((IPersistFile)link).Load(path,0);
            var target=new StringBuilder(32768);
            var args=new StringBuilder(1024);
            var description=new StringBuilder(1024);
            link.GetPath(target,target.Capacity,IntPtr.Zero,4);
            link.GetArguments(args,args.Capacity);
            link.GetDescription(description,description.Capacity);
            var value=target.ToString();
            if(args.ToString()!=Argument||description.ToString()!=Marker||!Path.IsPathFullyQualified(value)||
                !Path.GetFileName(value).Equals(VerifiedBundle.App,StringComparison.OrdinalIgnoreCase))
                return new(LoginState.Conflict,id);
            bool same=string.Equals(value,exe,StringComparison.OrdinalIgnoreCase);
            return new(same?LoginState.On:LoginState.OtherVersion,id);
        }finally{Marshal.FinalReleaseComObject(link);}
    }

    // Only called on an explicit click. An unrelated or externally changed shortcut is never replaced.
    internal void Change(LoginStatus displayed)
    {
        if(displayed.State is LoginState.Unavailable or LoginState.Conflict || Read()!=displayed)
            throw new IOException(L.S("Автозагрузка изменилась. Открой настройки заново."));
        if(displayed.State==LoginState.On){
            File.Delete(Shortcut);
            if(Read().State!=LoginState.Off)throw Failed();
            return;
        }
        if(!File.Exists(exe))throw Failed();
        PathRules.CheckNoLinks(folder);
        Directory.CreateDirectory(folder);
        PathRules.CheckNoLinks(folder);
        // The temporary file is not a launchable shortcut until it is checked and renamed.
        string temp=Path.Combine(folder,"ArkLite-"+Guid.NewGuid().ToString("N")+".tmp");
        try{
            var link=(IShellLinkW)new ShellLink();
            try{
                link.SetPath(exe);
                link.SetWorkingDirectory(Path.GetDirectoryName(exe)!);
                link.SetArguments(Argument);
                link.SetDescription(Marker);
                link.SetShowCmd(1);
                ((IPersistFile)link).Save(temp,true);
            }finally{Marshal.FinalReleaseComObject(link);}
            if(Inspect(temp).State!=LoginState.On||Read()!=displayed)throw Failed();
            File.Move(temp,Shortcut,displayed.State==LoginState.OtherVersion);
            if(Read().State!=LoginState.On)throw Failed();
        }finally{
            if(File.Exists(temp)){PathRules.CheckNoLinks(temp);File.Delete(temp);}
        }
    }
    internal static IOException Failed()=>new(L.S("Не удалось изменить автозагрузку. Проверь доступ к папке автозагрузки Windows."));

    [ComImport,Guid("00021401-0000-0000-C000-000000000046")]
    class ShellLink {}
    [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLinkW
    {
        void GetPath([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,int size,IntPtr find,uint flags);
        void GetIDList(out IntPtr pidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder description,int size);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string description);
        void GetWorkingDirectory([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,int size);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string path);
        void GetArguments([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder args,int size);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short key);
        void SetHotkey(short key);
        void GetShowCmd(out int value);
        void SetShowCmd(int value);
        void GetIconLocation([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,int size,out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path,int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path,uint reserved);
        void Resolve(IntPtr window,uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
    }
}
