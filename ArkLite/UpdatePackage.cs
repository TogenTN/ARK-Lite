using System.IO.Compression;
namespace ArkLite;

internal static class UpdatePackage
{
    internal static readonly string[] Names=["ArkLite-Source.zip","ArkLite.exe","BUILD.txt","SHA256SUMS.txt",
        "START HERE - English.txt","THIRD-PARTY-NOTICES.txt","Как установить.txt"];
    static InvalidDataException Unexpected()=>new(L.S("Неверное содержимое архива ARK Lite. Установка отменена."));
    internal static string Unpack(Stream source,string folder,CancellationToken token)
    {
        using var zip=new ZipArchive(source,ZipArchiveMode.Read,true);
        if(zip.Entries.Count!=Names.Length||!Names.All(n=>zip.Entries.Count(e=>e.FullName==n)==1)||
            zip.Entries.Any(e=>e.Length is <=0 or >268435456)||zip.Entries.Sum(e=>e.Length)>536870912||
            zip.GetEntry("SHA256SUMS.txt")!.Length>4096)throw Unexpected();
        var sums=new Dictionary<string,string>(StringComparer.Ordinal);
        byte[] buffer=new byte[131072];
        foreach(var entry in zip.Entries){
            string output=Path.Combine(folder,entry.FullName);
            PathRules.CheckNoLinks(output);
            using var file=new FileStream(output,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None);
            using var stream=entry.Open();
            long done=0;
            while(true){
                token.ThrowIfCancellationRequested();
                int n=stream.Read(buffer);
                if(n==0)break;
                if((done+=n)>entry.Length)throw Unexpected();
                file.Write(buffer,0,n);
            }
            if(done!=entry.Length)throw Unexpected();
            file.Position=0;
            sums.Add(entry.FullName,Convert.ToHexString(SHA256.HashData(file)));
        }
        var digest=sums["SHA256SUMS.txt"];
        sums.Remove("SHA256SUMS.txt");
        foreach(var line in File.ReadAllLines(Path.Combine(folder,"SHA256SUMS.txt"))){
            if(line.Length<67||line[64..66]!="  "||!sums.Remove(line[66..],out var actual)||
                !actual.Equals(line[..64],StringComparison.OrdinalIgnoreCase))throw Unexpected();
        }
        if(sums.Count!=0)throw Unexpected();
        return digest;
    }
    internal static async Task<string> Install(LiteRelease release,string parent,Job job)=>
        (await Stage(release,parent,job)).Folder;
    internal static async Task<VerifiedBundle> Stage(LiteRelease release,string parent,Job job)
    {
        if(release.Number.CompareTo(ReleaseNumber.Current)<=0||release.Zip.Url!=LiteRelease.Address(release.Number))throw Unexpected();
        PathRules.CheckNoLinks(parent);
        var final=Path.Combine(parent,"ARK Lite "+release.Number.Label);
        if(Directory.Exists(final)||File.Exists(final))throw new IOException(L.S("Такая версия уже есть в выбранной папке. Выбери другую папку."));
        Storage.RequireSpace(parent,release.Zip.Size+(512L<<20),64L<<20);
        var work=Path.Combine(parent,".arklite-install-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        string input=Path.Combine(work,release.Number.Asset);
        bool published=false;
        try{
            await GitHubFiles.Download(release.Zip,input,job);
            job.Report(new(L.S("Проверка обновления"),release.Number.Tag),true);
            string digest;
            using(var file=new FileStream(input,FileMode.Open,FileAccess.Read,FileShare.Read)){
                GitHubFiles.Verify(file,release.Zip.Hash,release.Zip.Size);file.Position=0;
                digest=Unpack(file,work,job.Token);
            }
            var version=FileVersionInfo.GetVersionInfo(Path.Combine(work,"ArkLite.exe")).ProductVersion?.Split('+')[0];
            if(version!=release.Number.Label)throw Unexpected();
            job.Token.ThrowIfCancellationRequested();
            File.Delete(input);
            PathRules.CheckNoLinks(work);
            Directory.Move(work,final);
            published=true;
            return new(final,release.Number,digest);
        }finally{
            if(!published){
                // Only remove the known files this operation could have created.
                try{
                    PathRules.CheckNoLinks(work);
                    foreach(var name in Names.Append(release.Number.Asset))File.Delete(Path.Combine(work,name));
                    Directory.Delete(work,false);
                }catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
            }
        }
    }
}
