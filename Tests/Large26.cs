using ArkLite;
using System.IO;
using System.Security.Cryptography;
using System.ComponentModel;

internal static partial class Program
{
    // Explicit opt-in lab run. The original files are only opened for reading.
    static void Large26(string sandbox,string libraryRoot)
    {
        var lib=new Library(Path.GetFullPath(libraryRoot));
        string manifest=Path.Combine(lib.Apps,"appmanifest_2399830.acf");
        PathRules.CheckNoLinks(manifest);
        var acf=SteamFiles.ReadKv(manifest);
        Assert(acf["appid"].AsUnsignedInteger()==2399830&&acf["StateFlags"].AsUnsignedInteger()==4,"idle ASA");
        Assert(acf["installdir"].Value=="ARK Survival Ascended","installation");
        string folder=Path.Combine(lib.Apps,@"common\ARK Survival Ascended\ShooterGame\Content\Paks");
        PathRules.CheckNoLinks(folder);PathRules.RequireNtfs(sandbox);PathRules.CheckNoLinks(sandbox);
        Assert(!sandbox.StartsWith(lib.Apps,StringComparison.OrdinalIgnoreCase),"isolated laboratory");
        Assert(!SteamFiles.Running("ArkAscended")&&!SteamFiles.Running("ArkAscendedServer"),"idle game");
        var parts=new DirectoryInfo(folder).GetFiles().Where(p=>p.Length>1_000_000_000).ToArray();
        var large=parts.Where(p=>p.Extension==".ucas"&&p.Length>4*Storage.GiB&&p.Length<7*Storage.GiB).MinBy(p=>p.Length)!;
        var medium=parts.Where(p=>p.Extension==".pak"&&p.Length<3*Storage.GiB).MaxBy(p=>p.Length)!;
        var fixture=Fixture(sandbox);
        try{
            byte[] Digest(string path){using var f=SingleFile.OpenStable(path);return SHA256.HashData(f);}
            bool Test(FileInfo src,bool sparse,PackMode mode)
            {
                Storage.RequireSpace(fixture,src.Length*3);
                var file=Path.Combine(fixture,Guid.NewGuid().ToString("N")+src.Extension);
                var watch=System.Diagnostics.Stopwatch.StartNew();
                byte[] digest;
                using(var steam=SingleFile.OpenStable(src.FullName))
                using(var copy=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    if(sparse)Assert(SetSparse26(copy.SafeFileHandle,0x900C4,IntPtr.Zero,0,IntPtr.Zero,0,out _,IntPtr.Zero),"sparse test fixture");
                    using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    byte[] block=new byte[4<<20];
                    int n;
                    while((n=steam.Read(block))>0){copy.Write(block,0,n);hash.AppendData(block,0,n);}
                    copy.Flush(true);digest=hash.GetHashAndReset();
                }
                long before=Storage.Allocated(file);
                Assert(digest.SequenceEqual(Digest(file)),"same bytes as original");
                Console.WriteLine($"{src.Name}: copy {src.Length} bytes, allocated={before} / {File.GetAttributes(file)} in {watch.Elapsed.TotalSeconds:0.0} s");
                watch.Restart();bool applied=false;
                using(var stable=SingleFile.OpenStable(file,out var id)){
                    try{applied=Storage.Pack(stable.SafeFileHandle,mode);}
                    catch(Win32Exception e){Console.WriteLine($"rejected / error {e.NativeErrorCode}: {e.Message}");}
                    var current=Storage.Identify(stable.SafeFileHandle);
                    Console.WriteLine($"packed={applied} identity={id==current} time={watch.Elapsed.TotalSeconds:0.0}s mode={Storage.Mode(file)} attr={File.GetAttributes(file)}");
                }
                long after=Storage.Allocated(file);
                Console.WriteLine($"result={after} gain={(1-(double)after/before)*100:0.000}%");
                Assert(digest.SequenceEqual(Digest(file)),"hash after packing");
                if(Storage.Mode(file)!=null){
                    using(var stable=SingleFile.OpenStable(file))Storage.Restore(stable.SafeFileHandle);
                    Assert(Storage.Mode(file)==null&&digest.SequenceEqual(Digest(file)),"restored original bytes");
                    Console.WriteLine($"restored={Storage.Allocated(file)} attr={File.GetAttributes(file)}");
                }
                Assert(digest.SequenceEqual(Digest(src.FullName)),"original unchanged");
                return applied;
            }
            Test(medium,true,PackMode.Fast);
            if(!Test(large,true,PackMode.Fast))Test(large,false,PackMode.Fast);
            Console.WriteLine("PASS "+checks+" large copy checks");
        }finally{EndFixture(sandbox,fixture);}
    }
}
