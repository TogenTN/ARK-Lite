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
    internal void Validate(FileStream file,FileIdentity id,bool restore,CancellationToken ct)
    {
        if(Stamp.HasValue&&Stamp!=id)throw new IOException(L.S("Файл изменился. Повтори анализ."));
        // The staged stream already passed a full hash before it entered the compression queue.
        if(!restore&&Stamp.HasValue&&(Package.Hash.Length!=20||!Hashing.Hash(file,HashAlgorithmName.SHA1,ct).AsSpan().SequenceEqual(Package.Hash)))
            throw new InvalidDataException(L.S("Контрольная сумма не совпала. Выполни проверку файлов ARK в Steam."));
        Check?.Invoke();
    }
}
