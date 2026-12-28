using System.IO.Compression;
namespace ArkLite;

internal sealed record AutoPolicy(int Keep=5,int LimitGB=10)
{
    internal static readonly int[] Counts=[3,5,10,20];
    internal static readonly int[] Sizes=[5,10,20,50];
    internal bool Valid=>Counts.Contains(Keep)&&Sizes.Contains(LimitGB);
    internal long Bytes=>LimitGB*1_000_000_000L;
}

// A managed copy must have BOTH the archive comment and the digest stamped by
// the scheduled writer. Manual, legacy and pre-start copies are never enrolled.
internal static class AutoCopies
{
    internal const string Marker="ARK Lite scheduled backup v1";
    internal static string Digest(FileStream f,CancellationToken token)=>
        Convert.ToHexString(Hashing.Hash(f,HashAlgorithmName.SHA256,token));
    internal static bool Named(string path,long ticks)
    {
        string name=Path.GetFileName(path);
        string prefix="world-"+ticks.ToString(CultureInfo.InvariantCulture)+"-";
        return name.Length==prefix.Length+32+6+64+4&&name.StartsWith(prefix,StringComparison.Ordinal)&&
            Guid.TryParseExact(name.AsSpan(prefix.Length,32),"N",out _)&&name.AsSpan(prefix.Length+32,6).SequenceEqual("-auto-")&&
            name.EndsWith(".zip",StringComparison.Ordinal)&&name[^68..^4].All(char.IsAsciiHexDigitUpper);
    }
    static bool Owned(string folder,ArchiveInfo item)=>
        item.Managed&&Named(item.Path,item.Time)&&item.Size>0&&
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)),Path.GetDirectoryName(Path.GetFullPath(item.Path)),StringComparison.OrdinalIgnoreCase);
    internal static ArchiveInfo[] Excess(string folder,ArchiveInfo newest,IEnumerable<ArchiveInfo> all,int keep,long limit)
    {
        if(!Owned(folder,newest)||newest.Size>limit||keep<1)return [];
        int count=1;long used=newest.Size;
        List<ArchiveInfo> excess=[];
        bool full=false;
        foreach(var older in all.Where(a=>a.Time<newest.Time&&Owned(folder,a)&&
            string.Equals(a.Folder,newest.Folder,StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(a=>a.Time)){
            if(full||count>=keep||older.Size>limit-used){full=true;excess.Add(older);}
            else{used+=older.Size;count++;}
        }
        return excess.ToArray();
    }
    [DllImport("kernel32.dll",ExactSpelling=true,CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string name,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
    [DllImport("kernel32.dll",ExactSpelling=true,SetLastError=true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle file,int type,ref int data,uint size);

    static bool Matches(FileStream stream,ArchiveInfo item,CancellationToken token){
        if(stream.Length!=item.Size||!item.Path.EndsWith("-auto-"+Digest(stream,token)+".zip",StringComparison.Ordinal))return false;
        stream.Position=0;
        using var zip=new ZipArchive(stream,ZipArchiveMode.Read,true);
        return zip.Comment==Marker&&Recovery.SameWorld(zip,item);
    }

    // Delete by the same handle used for verification, never by a path from JSON.
    internal static bool Prune(string location,ArchiveInfo latest,AutoPolicy policy,CancellationToken token)
    {
        if(!policy.Valid||!Owned(location,latest)||latest.Size>policy.Bytes)return false;
        var remove=Excess(location,latest,Recovery.Archives(location),policy.Keep,policy.Bytes);
        if(remove.Length==0)return true;
        PathRules.CheckNoLinks(latest.Path);
        using var protect=SingleFile.OpenStable(latest.Path);
        if(!Matches(protect,latest,token))return false;
        foreach(var old in remove){
            token.ThrowIfCancellationRequested();
            try{
                PathRules.CheckNoLinks(old.Path);
                // GENERIC_READ | DELETE, share read only, OPEN_EXISTING, OPEN_REPARSE_POINT.
                using var handle=CreateFileW(Storage.Long(old.Path),0x80010000,1,IntPtr.Zero,3,0x00200000,IntPtr.Zero);
                if(handle.IsInvalid||Storage.EnsureLocation(handle,old.Path).Size!=old.Size)return false;
                using var input=new FileStream(handle,FileAccess.Read);
                if(!Matches(input,old,token))return false;
                token.ThrowIfCancellationRequested();
                int delete=1;
                if(!SetFileInformationByHandle(handle,4,ref delete,sizeof(int)))return false;
            }catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or Win32Exception or JsonException){return false;}
        }
        return true;
    }
}
