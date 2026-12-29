using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using ArkLite;

internal static partial class Program
{
    // Explicit, local-only benchmark. Read an identical bounded sample once,
    // hash it, then transform fresh copies in disposable, unregistered libraries.
    static async Task PackSpeed27(string root,string[] args)
    {
        if(args.Length<4||!Enum.TryParse<PackMode>(args[2],true,out var mode)||!Catalog.Modes.Contains(mode))throw new ArgumentException();
        string scratch=Path.GetFullPath(root);
        PathRules.RequireNtfs(scratch);
        var libs=SteamFiles.Libraries(args[1]);
        if(scratch.StartsWith(@"C:\",StringComparison.OrdinalIgnoreCase)||
            scratch.Split('\\').Contains("steamapps",StringComparer.OrdinalIgnoreCase)||
            libs.Any(l=>scratch.StartsWith(Path.TrimEndingDirectorySeparator(l.Root)+"\\",StringComparison.OrdinalIgnoreCase)))
            throw new IOException("Use a scratch directory outside C and Steam.");
        var game=libs.Select(Installed.Read).First(i=>i?.Complete==true)!;
        SteamFiles.EnsureQuiet(game);
        Storage.RequireSpace(scratch,2L<<30);
        var inputs=new List<(byte[] Data,byte[] Digest,string Ext)>();
        long total=0;
        string dir=Path.Combine(game.Lib.Game,@"ShooterGame\SeekFreeContent");
        PathRules.CheckNoLinks(dir);
        var options=new EnumerationOptions{RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.Offline|FileAttributes.Encrypted,MaxRecursionDepth=18};
        using var sample=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach(var item in new DirectoryInfo(dir).EnumerateFiles("*",options)){
            if(item.Length is <(2L<<20) or >(16L<<20))continue;
            if(!PathRules.Eligible(Path.GetRelativePath(game.Lib.Game,item.FullName),item.Length))continue;
            PathRules.CheckNoLinks(item.FullName);
            using var f=new FileStream(item.FullName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,1,FileOptions.SequentialScan);
            var stamp=Storage.EnsureLocation(f.SafeFileHandle,item.FullName);
            Assert(stamp.Size==item.Length,"source size");
            byte[] bytes=new byte[(int)item.Length];f.ReadExactly(bytes);
            Assert(Storage.EnsureLocation(f.SafeFileHandle,item.FullName)==stamp,"source stable");
            byte[] digest=SHA256.HashData(bytes);
            inputs.Add((bytes,digest,item.Extension));sample.AppendData(digest);total+=bytes.Length;
            if(total>=256L<<20)break;
        }
        SteamFiles.EnsureQuiet(game);
        Assert(total>64L<<20&&inputs.Count>=8,"need more sample data");
        Console.WriteLine($"Evolved sample bytes={total} files={inputs.Count} digest={Convert.ToHexString(sample.GetHashAndReset())}");
        foreach(var key in args.Skip(3)){
            int width=key=="auto"?0:int.Parse(key);
            if(width is <0 or >8)throw new ArgumentException();
            var policy=width==0?Safety.Standard:new Safety(Storage.Reserve,width);
            string fixture=Fixture(scratch);
            try{
                var lib=new Library(fixture);
                string folder=Directory.CreateDirectory(Path.Combine(lib.Game,@"ShooterGame\Content\Fixture")).FullName;
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(lib.Game,Catalog.Exe))!);
                File.WriteAllText(Path.Combine(lib.Game,Catalog.Exe),"fixture");
                string Name(int i)=>Path.Combine(folder,$"item{i:D4}"+inputs[i].Ext);
                for(int i=0;i<inputs.Count;i++)File.WriteAllBytes(Name(i),inputs[i].Data);
                File.WriteAllText(lib.Acf,"\"AppState\" { \"appid\" \"346110\" \"installdir\" \"ARK\" \"StateFlags\" \"4\" \"buildid\" \"12345\" \"SizeOnDisk\" \""+total+"\" \"InstalledDepots\" { \"346111\" { \"manifest\" \"1\" } } }");
                var app=Installed.Read(lib)!;
                using var job=new Job(_=>{});
                var initial=Maintenance.Analyze(app,job);
                Assert(initial.ToPack==total&&initial.Inaccessible==0&&initial.Files.Count==inputs.Count,"input");
                using var self=Process.GetCurrentProcess();
                var cpu=self.TotalProcessorTime;
                var clock=Stopwatch.StartNew();
                var result=await Maintenance.ChangeAsync(initial,mode,false,job,policy);
                clock.Stop();cpu=self.TotalProcessorTime-cpu;
                var after=Maintenance.Analyze(app,job);
                Assert(result.Skipped==0&&after.Inaccessible==0&&after.Owned==result.Changed&&after.Saved==result.Saved&&after.Remaining(mode)==0,"accounting");
                for(int i=0;i<inputs.Count;i++){
                    using var f=File.OpenRead(Name(i));
                    Assert(SHA256.HashData(f).AsSpan().SequenceEqual(inputs[i].Digest),"byte identity");
                }
                Console.WriteLine(FormattableString.Invariant($"sample {mode} {key} wall={clock.Elapsed.TotalSeconds:F3} cpu={cpu.TotalSeconds:F3} rate={total/1e6/clock.Elapsed.TotalSeconds:F1} saved={result.Saved} verified={inputs.Count}"));
            }finally{EndFixture(scratch,fixture);}
        }
        SteamFiles.EnsureQuiet(game);
    }
}
