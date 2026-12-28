using ArkLite;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

internal static partial class Program
{
    [DllImport("kernel32.dll",EntryPoint="DeviceIoControl",SetLastError=true)]
    static extern bool CompressProbe26(SafeFileHandle file,uint code,ref ushort input,uint inlength,IntPtr output,uint outlength,out uint returned,IntPtr overlapped);
    static void StreamProbe26(string sandbox,string libraryRoot)
    {
        var install=AsaInstall.Read(new Library(libraryRoot))??throw new IOException("No ASA");
        install.CheckIdle([]);PathRules.RequireNtfs(sandbox);
        Assert(!sandbox.StartsWith(install.Lib.Apps,StringComparison.OrdinalIgnoreCase),"isolated laboratory");
        var dir=Fixture(sandbox);
        try{
            var items=new DirectoryInfo(install.Paks).GetFiles("*.ucas").Where(x=>x.Length>4L*Storage.GiB).OrderByDescending(x=>x.Length).ToArray();
            long gain=0,plain=0;
            foreach(var item in items){
                const int chunk=2<<20;
                int n=item.Length>30_000_000_000?128:32;
                var bytes=new byte[chunk];
                string name=Path.Combine(dir,Guid.NewGuid().ToString("N")+".bin");
                long zeros=0;
                using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                using(var src=SingleFile.OpenStable(item.FullName))
                using(var dest=new FileStream(name,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
                    ushort data=1;
                    Assert(CompressProbe26(dest.SafeFileHandle,0x9c040,ref data,2,IntPtr.Zero,0,out _,IntPtr.Zero),"NTFS test stream");
                    for(int i=0;i<n;i++){
                        src.Position=Math.Clamp(((2*i+1)*src.Length/(n*2))/(64<<10)*(64<<10),0,src.Length-chunk);
                        src.ReadExactly(bytes);
                        for(int pos=0;pos<chunk;pos+=65536)if(!bytes.AsSpan(pos,65536).ContainsAnyExcept((byte)0))zeros+=65536;
                        hash.AppendData(bytes);dest.Write(bytes);
                    }
                    dest.Flush(true);
                }
                using var check=SingleFile.OpenStable(name);
                Assert(SHA256.HashData(check).SequenceEqual(hash.GetHashAndReset()),"NTFS stream integrity");
                long size=Storage.Allocated(name);
                Console.WriteLine($"{item.Name} {check.Length} -> {size} {(100d*(check.Length-size)/check.Length):0.000}% zero={zeros*100.0/check.Length:0.000}%");
                if(item.Length<30_000_000_000){gain+=check.Length-size;plain+=check.Length;}
            }
            Console.WriteLine($"map samples: {gain*100d/plain:0.000}% saved");
        }finally{EndFixture(sandbox,dir);}
    }
}
