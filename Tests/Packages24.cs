using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArkLite;
internal static partial class Program
{
    static void Packages24(string fixture)
    {
        var current=ReleaseNumber.Current;
        Assert(current!=null&&current.Major>=2,"informational version");
        var beta=new ReleaseNumber(2,4,0,1);
        Assert(ReleaseNumber.Parse("v2.4.0-beta.1")==beta,"beta tag");
        Assert(beta.CompareTo(new(2,3,99,0))>0&&beta.CompareTo(new(2,4,0,5))<0&&beta.CompareTo(new(2,4,0,0))<0,"version order");
        foreach(string s in new[]{"v2.4","v2.4.0-beta.0","v2.4.0-beta.2/../../x","v2.4.0-beta.2\n","2.4.0","v99.004.0","v2.4.0-rc1"})
            Assert(ReleaseNumber.Parse(s)==null,"invalid release tag");
        var link=LiteRelease.Address(beta);
        var digest="sha256:"+new string('f',64);
        string Feed(string url,string hash,bool draft=false)=>JsonSerializer.Serialize(new[]{
            new{tag_name=beta.Tag,draft,assets=new[]{new{state="uploaded",name=beta.Asset,size=123,digest=hash,browser_download_url=url}}}});
        Assert(LiteRelease.Find(Feed(link,digest))?.Number==beta,"GitHub release metadata");
        var next=new ReleaseNumber(2,4,0,2);
        Assert(next.Badge=="2.4 β2"&&next.Tag=="v2.4.0-beta.2"&&new ReleaseNumber(2,4,1,0).Badge=="2.4.1","labels follow the build");
        Assert(next.Asset==beta.Asset&&LiteRelease.Address(next)!=link,"previous launcher can find the new ZIP by tag");
        var older=Feed(link,digest)[1..^1];
        var newer=older.Replace(beta.Tag,next.Tag);
        foreach(var releases in new[]{newer+","+older,older+","+newer}){
            var found=LiteRelease.Find("["+releases+"]");
            Assert(found?.Number==next&&found.Number.CompareTo(beta)>0&&found.Number.CompareTo(next)==0&&
                found.Zip.Url==LiteRelease.Address(next),"Beta 1 sees Beta 2 exactly once regardless of feed order");
        }
        Assert(LiteRelease.Find(Feed(link,digest,true))==null&&LiteRelease.Find(Feed(link,""))==null,"draft or unverifiable");
        foreach(string bad in new[]{link.Replace("https","http"),link+"?other",link.Replace("TogenTN","other"),link.Replace("github.com","github.com.invalid")})
            Assert(LiteRelease.Find(Feed(bad,digest))==null,"reject noncanonical file link");
        Assert(GitHubFiles.AssetHost(new Uri("https://release-assets.githubusercontent.com/path?sig=123")),"signed asset host");
        foreach(string bad in new[]{"https://release-assets.githubusercontent.com.evil.invalid/","http://objects.githubusercontent.com/",
            "https://user@release-assets.githubusercontent.com/","https://release-assets.githubusercontent.com:8443/file"})
            Assert(!GitHubFiles.AssetHost(new Uri(bad)),"invalid redirect");
        byte[] bytes=Encoding.UTF8.GetBytes("known");
        var hash=Convert.ToHexString(SHA256.HashData(bytes));
        GitHubFiles.Verify(new MemoryStream(bytes),hash.ToLowerInvariant(),bytes.Length);
        Rejected(()=>GitHubFiles.Verify(new MemoryStream(bytes),new string('0',64),bytes.Length),"altered asset");
        Rejected(()=>GitHubFiles.Verify(new MemoryStream(bytes),hash,bytes.Length+1),"size mismatch");
        MemoryStream Zip(string kind){
            var data=new MemoryStream();
            using(var zip=new ZipArchive(data,ZipArchiveMode.Create,true)){
                string hashes="";
                void Entry(string name,byte[] body){
                    using var stream=zip.CreateEntry(name).Open();stream.Write(body);
                }
                foreach(string name in UpdatePackage.Names.Where(s=>s!="SHA256SUMS.txt")){
                    string save=name=="ArkLite.exe"?kind switch{"path"=>"../escape.exe","duplicate"=>"BUILD.txt",_=>name}:name;
                    Entry(save,kind=="empty"&&name=="BUILD.txt"?[]:bytes);
                    hashes+=(kind=="tamper"&&name=="ArkLite.exe"?new string('0',64):hash)+"  "+name+"\r\n";
                }
                if(kind=="extra")Entry("malicious.cmd",bytes);
                Entry("SHA256SUMS.txt",Encoding.UTF8.GetBytes(kind=="missing"?hashes.Split('\r')[0]:hashes));
            }
            data.Position=0;return data;
        }
        string folder=Directory.CreateDirectory(Path.Combine(fixture,"valid")).FullName;
        using(var zip=Zip("valid"))UpdatePackage.Unpack(zip,folder,CancellationToken.None);
        Assert(Directory.GetFiles(folder).Length==7&&File.ReadAllBytes(Path.Combine(folder,"ArkLite.exe")).SequenceEqual(bytes),"all verified package files");
        foreach(var invalid in new[]{"path","duplicate","empty","extra","tamper","missing"}){
            using var zip=Zip(invalid);
            string dir=Directory.CreateDirectory(Path.Combine(fixture,invalid)).FullName;
            Rejected(()=>UpdatePackage.Unpack(zip,dir,CancellationToken.None),"invalid archive "+invalid);
        }
        Assert(!File.Exists(Path.Combine(fixture,"escape.exe")),"no path traversal");
        using(var collision=Zip("valid"))Rejected(()=>UpdatePackage.Unpack(collision,folder,CancellationToken.None),"do not overwrite an existing file");
    }

    // Explicit, read-only release inspection apart from the temporary test directory.
    // CI's offline suites never request a GitHub download.
    static void CheckPackageFile(string root,string archive,string sha,string label)
    {
        string folder=Fixture(root);
        try{
            using var file=File.OpenRead(archive);
            GitHubFiles.Verify(file,sha,file.Length);file.Position=0;
            UpdatePackage.Unpack(file,folder,CancellationToken.None);
            var version=System.Diagnostics.FileVersionInfo.GetVersionInfo(Path.Combine(folder,"ArkLite.exe")).ProductVersion?.Split('+')[0];
            Assert(version==label,"package version matches tag "+version);
            Console.WriteLine("Verified ARK Lite release "+version+" and six inner hashes.");
        }finally{EndFixture(root,folder);}
    }
}
