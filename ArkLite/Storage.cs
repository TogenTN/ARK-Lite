namespace ArkLite;

internal enum PackMode : uint { Fast=0, Max=1, Balanced=2, Dense=3, Smart=4 }
internal readonly record struct FileIdentity(uint Volume, ulong Id, uint Links, long Size, long Modified)
{
    public string Stamp => $"{Volume:X8}:{Id:X16}:{Size:X}:{Modified:X}";
}

/// <summary>Windows Overlay Filter. Only operate on a single open ordinary file, never a directory.</summary>
internal static class Storage
{
    internal const long GiB = 1L << 30;
    internal const long Reserve = 3L * GiB;
    private const uint WofProviderFile = 2, DeleteExternalBacking = 0x90314;
    [StructLayout(LayoutKind.Sequential)]
    private struct Compression { public uint Algorithm, Flags; }
    [StructLayout(LayoutKind.Sequential)]
    private struct ExternalInfo { public uint Version, Provider, FileVersion, Algorithm, Flags; }
    [StructLayout(LayoutKind.Sequential,Size=16)]
    private struct CompressionInfo { public long CompressedFileSize; }
    [DllImport("kernel32.dll",SetLastError=true,ExactSpelling=true)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle handle,int cls,out CompressionInfo info,int length);
    [DllImport("kernel32.dll",EntryPoint="DeviceIoControl",ExactSpelling=true,SetLastError=true)]
    private static extern bool ReadExternalBacking(SafeFileHandle handle,uint code,IntPtr input,int inputLength,
        out ExternalInfo output,int outputLength,out int returned,IntPtr overlapped);
    [StructLayout(LayoutKind.Sequential)]
    private struct HandleInfo
    {
        public uint Attributes, CreationLow, CreationHigh, AccessLow, AccessHigh, WriteLow, WriteHigh,
            Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }
    [DllImport("wofutil.dll", ExactSpelling=true)]
    private static extern int WofSetFileDataLocation(SafeFileHandle handle, uint provider, ref Compression info, uint len);
    [DllImport("wofutil.dll", ExactSpelling=true, CharSet=CharSet.Unicode)]
    private static extern int WofIsExternalFile(string path, out int external, out uint provider, out Compression info, ref uint size);
    [DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode, ExactSpelling=true)]
    private static extern uint GetCompressedFileSizeW(string path, out uint high);
    [DllImport("kernel32.dll", SetLastError=true)]
    private static extern bool DeviceIoControl(SafeFileHandle file, uint code, IntPtr input, uint inputLength,
        IntPtr output, uint outputLength, out uint returned, IntPtr overlapped);
    [DllImport("kernel32.dll", SetLastError=true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out HandleInfo info);
    [DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)]
    private static extern bool GetDiskFreeSpaceW(string root, out uint sectors, out uint sectorSize, out uint free, out uint total);
    [DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, [Out] char[] buffer, uint length, uint flags);

    internal static long Free(string path) => new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))!).AvailableFreeSpace;
    internal static int Cluster(string path) => GetDiskFreeSpaceW(Path.GetPathRoot(Path.GetFullPath(path))!,
        out var n,out var s,out _,out _) ? checked((int)(n*s)) : 4096;
    internal static long Round(long bytes, int cluster) => (bytes+cluster-1)/cluster*cluster;
    internal static string Long(string path) => path.StartsWith(@"\\?\") ? path : @"\\?\"+Path.GetFullPath(path);
    internal static long Allocated(string path)
    {
        uint low=GetCompressedFileSizeW(Long(path),out uint high);
        if(low==uint.MaxValue && Marshal.GetLastWin32Error()!=0) throw new Win32Exception();
        return ((long)high<<32)|low;
    }
    internal static FileIdentity Identify(SafeFileHandle handle)
    {
        if(!GetFileInformationByHandle(handle,out var i)) throw new Win32Exception();
        return new FileIdentity(i.Volume,((ulong)i.IndexHigh<<32)|i.IndexLow,i.Links,
            ((long)i.SizeHigh<<32)|i.SizeLow, ((long)i.WriteHigh<<32)|i.WriteLow);
    }
    // FILE_COMPRESSION_INFO and FSCTL_GET_EXTERNAL_BACKING refer to the open file.
    // Some storage filters do not support those queries. Retain the original
    // name-based calls in that case, including unknown provider handling.
    internal static long Allocated(SafeFileHandle handle,string path)
    {
        const int FileCompressionInfo=8;
        return GetFileInformationByHandleEx(handle,FileCompressionInfo,out var info,16)&&info.CompressedFileSize>=0
            ?info.CompressedFileSize:Allocated(path);
    }
    internal static PackMode? Mode(SafeFileHandle handle,string path)
    {
        const uint GetExternalBacking=0x90310;
        if(ReadExternalBacking(handle,GetExternalBacking,IntPtr.Zero,0,out var info,20,out int n,IntPtr.Zero)){
            if(n==20&&info.Version==1&&info.Provider==WofProviderFile&&info.FileVersion==1&&info.Algorithm<=3)
                return (PackMode)info.Algorithm;
        }else if(Marshal.GetLastWin32Error()==342)return null; // ERROR_OBJECT_NOT_EXTERNALLY_BACKED
        return Mode(path);
    }
    internal static FileIdentity EnsureLocation(SafeFileHandle handle,string path)
    {
        var pool=System.Buffers.ArrayPool<char>.Shared;
        char[] buffer=pool.Rent(Math.Max(512,path.Length+8));
        try{
            uint n=GetFinalPathNameByHandleW(handle,buffer,(uint)buffer.Length,0);
            if(n==0 || n>=buffer.Length)throw new IOException(L.S("Не удалось проверить путь файла."));
            ReadOnlySpan<char> found=buffer.AsSpan(0,(int)n);
            if(found.StartsWith(@"\\?\"))found=found[4..];
            string expected=Path.IsPathFullyQualified(path)?path:Path.GetFullPath(path);
            ReadOnlySpan<char> value=expected.AsSpan();
            if(value.StartsWith(@"\\?\"))value=value[4..];
            if(!found.Equals(value,StringComparison.OrdinalIgnoreCase))
                throw new IOException(L.S("Файл находится по другому пути. Ссылки не поддерживаются."));
            var identity=Identify(handle);
            if(identity.Links!=1) throw new IOException(L.S("Файл имеет несколько жёстких ссылок."));
            return identity;
        }finally{pool.Return(buffer);}
    }
    internal static PackMode? Mode(string path)
    {
        uint size=8;
        int hr=WofIsExternalFile(Long(path),out int isExternal,out uint provider,out var info,ref size);
        if(hr<0) throw new Win32Exception(hr & 0xffff, L.F($"Не удалось проверить сжатие Windows (0x{hr:X8})."));
        if(isExternal==0) return null;
        if(provider!=WofProviderFile || info.Algorithm>3) throw new IOException(L.S("Неизвестный тип хранения файла."));
        return (PackMode)info.Algorithm;
    }
    internal static bool Pack(SafeFileHandle handle, PackMode mode)
    {
        if((uint)mode>3)throw new ArgumentOutOfRangeException(nameof(mode));
        Compression info=new(){Algorithm=(uint)mode, Flags=0};
        int hr=WofSetFileDataLocation(handle,WofProviderFile,ref info,8);
        if(hr==unchecked((int)0x80070158)) return false; // ERROR_COMPRESSION_NOT_BENEFICIAL (344)
        if(hr<0) throw new Win32Exception(hr & 0xffff, L.F($"Сжатие Windows (0x{hr:X8}). ")+new Win32Exception(hr&0xffff).Message);
        return true;
    }
    internal static void Restore(SafeFileHandle handle)
    {
        if(!DeviceIoControl(handle,DeleteExternalBacking,IntPtr.Zero,0,IntPtr.Zero,0,out _,IntPtr.Zero))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }
    internal static void RequireSpace(string location,long bytes,long reserve=Reserve)
    {
        long gap=checked(bytes+reserve)-Free(location);
        if(gap>0)throw new IOException(DiskRoom.Low(Path.GetPathRoot(location)!.TrimEnd('\\'),gap)
            +" "+L.F($"В расчёт включён резерв {Catalog.SimpleSize(reserve)}."));
    }
}
