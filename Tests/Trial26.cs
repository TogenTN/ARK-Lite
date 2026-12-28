using ArkLite;
using System.IO;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

internal static partial class Program
{
    // Opt-in, read-only game sampling. All transforms and simulated patch writes stay inside test fixtures.
    static void Trial26(string sandbox,string libraryRoot)
    {
        var lib=new Library(Path.GetFullPath(libraryRoot));
        string manifest=Path.Combine(lib.Apps,"appmanifest_2399830.acf");
        PathRules.CheckNoLinks(manifest);
        var config=SteamFiles.ReadKv(manifest);
        Assert(config["appid"].AsUnsignedInteger()==2399830&&config["StateFlags"].AsUnsignedInteger()==4,"finished ASA installation");
        string root=PathRules.FileUnder(Path.Combine(lib.Apps,"common"),config["installdir"].Value!);
        string folder=Path.Combine(root,@"ShooterGame\Content\Paks");
        PathRules.CheckNoLinks(folder);PathRules.RequireNtfs(sandbox);
        Assert(!sandbox.StartsWith(lib.Apps,StringComparison.OrdinalIgnoreCase),"isolated directory");
        Assert(!SteamFiles.Running("ArkAscended")&&!SteamFiles.Running("ArkAscendedServer"),"idle game");
        var fixture=Fixture(sandbox);
        try{
            byte[] Digest(string path){using var f=SingleFile.OpenStable(path);return SHA256.HashData(f);}
            long Disk(string path)=>Storage.Allocated(path);
            void Test(string file,PackMode mode,byte[] original,string label,bool patch)
            {
                long initial=Disk(file);
                bool packed;
                using(var f=SingleFile.OpenStable(file))packed=Storage.Pack(f.SafeFileHandle,mode);
                long after=Disk(file);
                Assert(original.SequenceEqual(Digest(file)),"same data after packing");
                Console.WriteLine($"trial {label} {mode} plain={initial} packed={after} gain={(1-(double)after/initial)*100:0.000}% mode={Storage.Mode(file)} success={packed}");
                if(patch&&packed){
                    string update=Path.Combine(fixture,"replacement.bin");
                    using(var source=SingleFile.OpenStable(file))
                    using(var target=new FileStream(update,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                        source.CopyTo(target);
                        target.Position=source.Length/2;
                        target.WriteByte(77);target.Flush(true);
                    }
                    byte[] v2=Digest(update);
                    Console.WriteLine($"before commit: old={Disk(file)}, replacement={Disk(update)}, combined={Disk(file)+Disk(update)}");
                    File.Move(update,file,true);
                    Assert(Storage.Mode(file)==null&&v2.SequenceEqual(Digest(file)),"replacement has no WOF compression");
                    long replaced=Disk(file);
                    using(var f=SingleFile.OpenStable(file))Assert(Storage.Pack(f.SafeFileHandle,mode),"can recompress replacement");
                    Assert(v2.SequenceEqual(Digest(file)),"new hash after recompression");
                    long repacked=Disk(file);
                    using(var f=new FileStream(file,FileMode.Open,FileAccess.Write,FileShare.None)){
                        f.WriteByte(87);f.Flush(true);
                    }
                    Assert(Storage.Mode(file)==null,"in-place change clears WOF");
                    Console.WriteLine($"post-update {mode}: replaced={replaced}, repacked={repacked}, after write={Disk(file)}");
                }
                if(Storage.Mode(file)!=null){using var f=SingleFile.OpenStable(file);Storage.Restore(f.SafeFileHandle);}
                if(!patch)Assert(original.SequenceEqual(Digest(file)),"restored exactly");
            }
            var parts=new DirectoryInfo(folder).GetFiles().Where(f=>f.Extension.ToLowerInvariant() is ".pak" or ".ucas" or ".utoc").OrderByDescending(f=>f.Length).ToArray();
            Console.WriteLine($"build={config["buildid"].Value} packs={parts.Length} logical={parts.Sum(p=>p.Length)} allocated={parts.Sum(p=>Disk(p.FullName))}");
            foreach(var g in parts.GroupBy(f=>f.Extension)){
                Console.WriteLine($"{g.Key} logical={g.Sum(p=>p.Length)} disk={g.Sum(p=>Disk(p.FullName))} WOF={g.Count(p=>Storage.Mode(p.FullName)!=null)}");
            }
            Storage.RequireSpace(fixture,4L<<30);
            const int slice=4<<20;
            string sample=Path.Combine(fixture,"sample.bin");
            byte[] block=new byte[slice];
            void Stratified(FileInfo[] set,int count)
            {
                long total=set.Sum(f=>f.Length);
                using var output=new FileStream(sample,FileMode.Create,FileAccess.Write,FileShare.None);
                var positions=new Dictionary<string,int>();
                for(int i=0;i<count;i++){
                    long pos=(2*i+1)*total/(2*count);var p=set[0];
                    foreach(var entry in set){p=entry;if(pos<p.Length)break;pos-=p.Length;}
                    Assert(p.Length>=slice,"sample length");
                    using var source=SingleFile.OpenStable(p.FullName);
                    source.Position=Math.Clamp((pos-slice/2)/4096*4096,0,p.Length-slice);
                    source.ReadExactly(block);output.Write(block);
                    positions[p.Name]=positions.GetValueOrDefault(p.Name)+1;
                }
                output.Flush(true);
                Console.WriteLine("samples: "+string.Join(", ",positions.Select(pair=>pair.Key+" x"+pair.Value)));
            }
            Stratified(parts.Where(p=>p.Length>=(4L<<30)).ToArray(),128);
            var hash=Digest(sample);
            foreach(var mode in new[]{PackMode.Fast,PackMode.Dense,PackMode.Max})Test(sample,mode,hash,"large-ucas",false);
            string small=Path.Combine(fixture,"small.bin");
            foreach(var p in parts.Where(p=>p.Length>=90_000_000L&&p.Length<1_000_000_000L)){
                using(var stream=SingleFile.OpenStable(p.FullName))
                using(var target=File.Create(small)){stream.CopyTo(target);}
                var expected=Digest(small);
                Test(small,PackMode.Fast,expected,p.Name,false);
                Test(small,PackMode.Max,expected,p.Name,true);
                Assert(Digest(p.FullName).SequenceEqual(expected),"unchanged game package");
            }
            Stratified(parts.Where(p=>p.Extension==".pak"&&p.Length>100_000_000).ToArray(),16);
            hash=Digest(sample);Test(sample,PackMode.Fast,hash,"pak",false);Test(sample,PackMode.Max,hash,"pak",false);
            string sparse=Path.Combine(fixture,"sparse.bin");
            using(var f=File.Create(sparse)){
                Assert(SetSparse26(f.SafeFileHandle,0x900C4,IntPtr.Zero,0,IntPtr.Zero,0,out _,IntPtr.Zero),"sparse test");
                f.Write(block);f.Flush(true);
            }
            using(var f=SingleFile.OpenStable(sparse)){
                try{Console.WriteLine("sparse sample: "+Storage.Pack(f.SafeFileHandle,PackMode.Max));}
                catch(System.ComponentModel.Win32Exception e){Console.WriteLine("sparse sample rejected: "+e.NativeErrorCode);}
            }
            Assert(Digest(sparse).SequenceEqual(SHA256.HashData(block)),"sparse file preserved");
            Console.WriteLine("PASS "+checks+" read-only sample checks");
        }finally{EndFixture(sandbox,fixture);}
    }
    [DllImport("kernel32.dll",EntryPoint="DeviceIoControl",SetLastError=true)]
    static extern bool SetSparse26(SafeFileHandle file,uint code,IntPtr input,uint inlength,IntPtr output,uint outlength,out uint returned,IntPtr overlapped);
}
