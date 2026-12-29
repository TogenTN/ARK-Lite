using System.Text.RegularExpressions;
namespace ArkLite;

internal sealed record AsaWrite(string PathName,AsaPackage Package,FileIdentity? Stamp,Action? Check)
{
    internal const long WofLimit=5L*Storage.GiB;
    internal const long HoleLimit=512L*Storage.GiB;
    static readonly Regex FilePattern=new(@"\A(?:pakchunk[0-9]{1,5}(?:optional)?-Windows|global)\.(?:pak|utoc|ucas)\z",
        RegexOptions.CultureInvariant|RegexOptions.IgnoreCase|RegexOptions.NonBacktracking);
    internal static bool Asset(string relative,long size)=>size>=16384&&size<=HoleLimit&&
        string.Equals(Path.GetDirectoryName(relative),AsaInstall.Packages,StringComparison.OrdinalIgnoreCase)&&
        FilePattern.IsMatch(Path.GetFileName(relative));
    internal static bool Small(string relative,long size)=>size<=WofLimit&&Asset(relative,size);
    internal static bool Large(string relative,long size)=>size>WofLimit&&Asset(relative,size)
        &&relative.EndsWith(".ucas",StringComparison.OrdinalIgnoreCase);
    internal bool Accept(string path,string relative,long size)=>Small(relative,size)&&
        string.Equals(PathName,path,StringComparison.OrdinalIgnoreCase)&&Package.Length==size&&
        string.Equals(Package.Name,Path.GetFileName(relative),StringComparison.OrdinalIgnoreCase);
    internal byte[] BeforeChange(FileStream file,FileIdentity id,bool restore,CancellationToken ct,byte[]? transferred)
    {
        // The staged stream already passed a full hash before it entered the compression queue.
        if(!Stamp.HasValue){
            if(restore||transferred is not {Length:20}||!transferred.AsSpan().SequenceEqual(Package.Hash))
                throw new IOException(L.S("Файл изменился. Повтори анализ."));
            return transferred;
        }
        if(Stamp!=id||transferred!=null)throw new IOException(L.S("Файл изменился. Повтори анализ."));
        // For installed files read once before the transform, computing both the
        // Steam digest and an independent digest for the post-compression check.
        using var steam=restore?null:IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        var digest=Hashing.Hash(file,HashAlgorithmName.SHA256,ct,steam);
        if(steam!=null&&(Package.Hash.Length!=20||!steam.GetHashAndReset().AsSpan().SequenceEqual(Package.Hash)))
            throw new InvalidDataException(L.S("Контрольная сумма не совпала. Выполни проверку файлов ARK в Steam."));
        Check?.Invoke();
        return digest;
    }
}
