using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
namespace ArkLite;

// Local data never appears in a game profile, a server invite, or workspace-v21.json.
internal sealed record Contact(string Host,string Nick,byte[] Key,long SeenUtc=0);
internal sealed record ContactBook(string Nick,bool Enabled,bool ShareWorld,Contact[] List,int Format=1)
{
    internal static ContactBook Empty=>new("",false,false,[]);
    internal const int Capacity=60;
    internal static string Nickname(string? name)
    {
        string safe=name?.Trim()??"";
        if(safe.Length is 0 or >24||!Regex.IsMatch(safe,@"\A[\p{L}\p{N} ._\[\]()+\-]+\z"))
            throw new InvalidDataException(L.S("Введи имя до 24 символов. Используй буквы, цифры, пробелы, скобки, точки, дефис или подчёркивание."));
        return safe;
    }
    internal ContactBook Validate()
    {
        if(Format!=1||List==null||List.Length>Capacity||Nick==null||(Enabled||Nick!="")&&Nickname(Nick)!=Nick)
            throw new InvalidDataException();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var person in List){
            if(person==null||!seen.Add(person.Host)||!IPAddress.TryParse(person.Host,out var ip)||
                ip.ToString()!=person.Host||ip.AddressFamily!=AddressFamily.InterNetwork||
                person.Key?.Length!=32||person.SeenUtc<0||person.SeenUtc>DateTimeOffset.MaxValue.ToUnixTimeSeconds()||
                Nickname(person.Nick)!=person.Nick)throw new InvalidDataException();
        }
        return this;
    }
    internal ContactBook Put(Contact next)
    {
        if(List.Length>=Capacity&&!List.Any(f=>f.Host==next.Host))throw new InvalidDataException(L.S("Список друзей заполнен. Удали старый контакт."));
        return (this with{List=[next,.. List.Where(p=>p.Host!=next.Host)]}).Validate();
    }
}
internal sealed class ContactVault(string path)
{
    const int MaxSize=131072;
    static readonly byte[] purpose="ArkLite / contacts / 1"u8.ToArray();
    internal static ContactVault Default=>new(Path.Combine(LocalStore.Folder,"friends-v1.dat"));
    internal ContactBook Load()
    {
        PathRules.CheckNoLinks(path);
        if(!File.Exists(path))return ContactBook.Empty;
        using var file=SingleFile.OpenStable(path);
        if(file.Length is <=0 or >MaxSize)throw new InvalidDataException();
        byte[] data=new byte[file.Length];file.ReadExactly(data);
        var json=ProtectedData.Unprotect(data,purpose,DataProtectionScope.CurrentUser);
        try{return (JsonSerializer.Deserialize<ContactBook>(json,LocalStore.Json)??throw new InvalidDataException()).Validate();}
        finally{CryptographicOperations.ZeroMemory(json);}
    }
    internal void Save(ContactBook profile)
    {
        byte[] data=JsonSerializer.SerializeToUtf8Bytes(profile.Validate(),LocalStore.Json);
        try{
            var protectedBytes=ProtectedData.Protect(data,purpose,DataProtectionScope.CurrentUser);
            if(protectedBytes.Length>MaxSize)throw new InvalidDataException();
            LocalStore.Write(path,protectedBytes,true);
        }finally{CryptographicOperations.ZeroMemory(data);}
    }
}

// One private invite per new friend. Only the owner can approve a request.
// A short checksum catches typing mistakes. It is not used for authentication.
internal sealed record FriendCode(IPAddress Address,byte[] Token)
{
    internal const string Prefix="AF2-";
    internal static bool LooksLike(string text)=>text.TrimStart().StartsWith(Prefix,StringComparison.OrdinalIgnoreCase);
    internal static FriendCode Create(IPAddress local)=>new(local,RandomNumberGenerator.GetBytes(16));
    internal string Encode()
    {
        if(Address.AddressFamily!=AddressFamily.InterNetwork||Token.Length!=16)throw new InvalidDataException();
        byte[] data=new byte[22];
        Address.GetAddressBytes().CopyTo(data,0);
        Token.CopyTo(data,4);
        SHA256.HashData(data.AsSpan(0,20)).AsSpan(0,2).CopyTo(data.AsSpan(20));
        return Prefix+Convert.ToBase64String(data).TrimEnd('=').Replace('+','-').Replace('/','_');
    }
    internal static FriendCode Parse(string text)
    {
        text=text.Trim();
        if(!LooksLike(text)||text.Length!=34)throw Bad();
        Span<byte> data=stackalloc byte[22];
        if(!Convert.TryFromBase64String(text[4..].Replace('-','+').Replace('_','/')+"==",data,out int n)||n!=22)throw Bad();
        var result=new FriendCode(new IPAddress(data[..4]),data[4..20].ToArray());
        if(!string.Equals(result.Encode()[4..],text[4..],StringComparison.Ordinal))throw Bad();
        return result;
    }
    static InvalidDataException Bad()=>new(L.S("Проверь код друга. Он начинается с AF2- и содержит 34 символа."));
}
