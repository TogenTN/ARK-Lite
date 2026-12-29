using System.Runtime.CompilerServices;
namespace ArkLite;

// An instantaneous snapshot for a single guard or UI tick. Never cache a
// process result across operations, authentication, waits or disk writes.
internal readonly record struct GameActivity(bool Steam,bool EvolvedClient,bool EvolvedServer,bool AsaClient,bool AsaServer)
{
    internal bool Evolved=>EvolvedClient||EvolvedServer;
    internal bool Ascended=>AsaClient||AsaServer;
    [InlineArray(260)] struct ImageName { ushort first; }
    [StructLayout(LayoutKind.Sequential)]
    struct Entry
    {
        internal uint Size,Usage,ProcessId;
        internal nuint Heap;
        internal uint Module,Threads,Parent;
        internal int Priority;
        internal uint Flags;
        internal ImageName Name;
    }
    [DllImport("kernel32.dll",ExactSpelling=true,SetLastError=true)]
    static extern SafeFileHandle CreateToolhelp32Snapshot(uint flags,uint id);
    [DllImport("kernel32.dll",ExactSpelling=true,SetLastError=true)]
    static extern bool Process32FirstW(SafeFileHandle snapshot,ref Entry entry);
    [DllImport("kernel32.dll",ExactSpelling=true,SetLastError=true)]
    static extern bool Process32NextW(SafeFileHandle snapshot,ref Entry entry);

    internal static GameActivity Read()
    {
        if(TryRead(out var result))return result;
        // Fall back to the managed queries on a failed or truncated snapshot.
        return new(SteamFiles.Running("steam"),
            SteamFiles.Running("ShooterGame")||SteamFiles.Running("ShooterGame_BE"),SteamFiles.Running("ShooterGameServer"),
            SteamFiles.Running("ArkAscended")||SteamFiles.Running("ArkAscended_BE"),
            SteamFiles.Running("ArkAscendedServer")||SteamFiles.Running("ArkAscendedServer_BE"));
    }
    internal static bool TryRead(out GameActivity result)
    {
        result=default;
        using var snapshot=CreateToolhelp32Snapshot(2,0); // TH32CS_SNAPPROCESS
        Entry entry=new(){Size=(uint)Unsafe.SizeOf<Entry>()};
        if(snapshot.IsInvalid||!Process32FirstW(snapshot,ref entry))return false;
        do{
            ReadOnlySpan<ushort> image=entry.Name;
            int length=image.IndexOf((ushort)0);
            if(length<0)return false;
            result=result.Include(MemoryMarshal.Cast<ushort,char>(image[..length]));
        }while(Process32NextW(snapshot,ref entry));
        return Marshal.GetLastWin32Error()==18; // ERROR_NO_MORE_FILES
    }
    internal GameActivity Include(ReadOnlySpan<char> image)
    {
        const StringComparison ci=StringComparison.OrdinalIgnoreCase;
        if(image.EndsWith(".exe",ci))image=image[..^4];
        if(image.Equals("steam",ci))return this with{Steam=true};
        if(image.Equals("ShooterGame",ci)||image.Equals("ShooterGame_BE",ci))return this with{EvolvedClient=true};
        if(image.Equals("ShooterGameServer",ci))return this with{EvolvedServer=true};
        if(image.Equals("ArkAscended",ci)||image.Equals("ArkAscended_BE",ci))return this with{AsaClient=true};
        if(image.Equals("ArkAscendedServer",ci)||image.Equals("ArkAscendedServer_BE",ci))return this with{AsaServer=true};
        return this;
    }
}
