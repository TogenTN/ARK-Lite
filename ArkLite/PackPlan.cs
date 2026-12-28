using System.Buffers.Binary;
namespace ArkLite;

// One read-only Windows query per pass, on the drive the user selected.
// Never start extra work on an unrecognised device or in quiet mode.
internal enum DriveClass { Unknown, Solid, Rotating }
internal readonly record struct PackPlan(int Large,int Small)
{
    const uint QueryProperty=0x002D1400;
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string name,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool DeviceIoControl(SafeFileHandle file,uint code,byte[] query,uint inputLength,
        [Out] byte[] payload,uint outputLength,out uint returned,IntPtr overlapped);
    internal static DriveClass Detect(string folder)
    {
        if(!OperatingSystem.IsWindows()||!Path.IsPathFullyQualified(folder))return DriveClass.Unknown;
        string? root=Path.GetPathRoot(folder);
        if(root is not {Length:3}||!char.IsAsciiLetter(root[0])||root[1]!=':')return DriveClass.Unknown;
        try{
            using var volume=CreateFileW(@"\\.\"+root[..2],0,7,IntPtr.Zero,3,0,IntPtr.Zero);
            if(volume.IsInvalid)return DriveClass.Unknown;
            byte[] query=new byte[12], output=new byte[64];
            BinaryPrimitives.WriteUInt32LittleEndian(query,7); // StorageDeviceSeekPenaltyProperty
            if(!DeviceIoControl(volume,QueryProperty,query,(uint)query.Length,output,(uint)output.Length,out uint n,IntPtr.Zero)||
               n<9||BinaryPrimitives.ReadUInt32LittleEndian(output.AsSpan(4))<9)return DriveClass.Unknown;
            return output[8] switch{0=>DriveClass.Solid,1=>DriveClass.Rotating,_=>DriveClass.Unknown};
        }catch(Exception e)when(e is Win32Exception or IOException or UnauthorizedAccessException or NotSupportedException){return DriveClass.Unknown;}
    }
    internal static PackPlan For(Safety policy,bool restore,DriveClass disk,int cores)
    {
        if(!policy.Tune||policy.Parallelism<=1||restore||disk==DriveClass.Unknown)
            return new(policy.Parallelism,policy.Parallelism);
        if(disk==DriveClass.Rotating)return new(1,1);
        int workers=Math.Clamp(cores,1,8);
        return new(Math.Min(workers,policy.Parallelism),Math.Min(workers,6));
    }
    internal static PackPlan Select(Safety policy,bool restore,string folder)=>
        For(policy,restore,policy.Tune&&!restore&&policy.Parallelism>1?Detect(folder):DriveClass.Unknown,Environment.ProcessorCount);
}

internal static class ExpressScope
{
    internal const int Default=2;
    internal static bool Valid(int mib)=>mib is 2 or 8 or 32;
    // Keep both size accounting and incomplete-work accounting independent.
    // Small files are deferred, not marked packed or unhelpful in the journal.
    internal static Scan LargeOnly(this Scan complete,int minMiB=Default)
    {
        if(!Valid(minMiB)||complete.IsExpress)throw new ArgumentOutOfRangeException(nameof(minMiB));
        long floor=(long)minMiB<<20;
        var selected=new List<Candidate>();long previous=0,deferred=0;int count=0;
        foreach(var f in complete.Files){
            if(f.Length>=floor){selected.Add(f);continue;}
            previous+=complete.SavedBy(f);
            if(!complete.Handled(f,PackMode.Fast)){deferred+=f.Length;count++;}
        }
        return complete with{Files=selected,MinimumMiB=minMiB,OutsideSaved=previous,Deferred=deferred,DeferredCount=count};
    }
}
