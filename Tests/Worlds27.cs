using System.IO;
using System.Security.Cryptography;
using ArkLite;
using ArkLite.Delta;
internal static partial class Program
{
    // Opt-in offline integration test. The real library is only a shared-read source.
    // Copy just inspected world data under a fresh fixture, never server INIs.
    static void Worlds27(string root,string client)
    {
        string work=Path.GetFullPath(root);
        PathRules.RequireNtfs(work);
        var libs=SteamFiles.Libraries(client);
        if(Path.GetPathRoot(work)!.Equals(@"C:\",StringComparison.OrdinalIgnoreCase)||
           libs.Any(l=>work.StartsWith(l.Root,StringComparison.OrdinalIgnoreCase))||
           work.Split('\\').Contains("steamapps",StringComparer.OrdinalIgnoreCase))throw new IOException("Choose a separate data drive folder");
        var game=AsaInstall.Find(libs)??throw new IOException("No local game");
        var host=AsaServer.Find(libs);
        if(AsaInstall.Active()||!game.Ready||game.Lib.IsTransferring)throw new IOException("Game busy");
        var marker=PatchLedger.Digest(game.Lib.Acf);
        var candidates=AsaWorlds.Inspect(game.Lib,false,default).Live.Concat(host==null?[]:AsaWorlds.Inspect(host.Lib,true,default).Live).ToArray();
        var sum=candidates.Sum(c=>c.Bytes);
        if(sum>4L<<30||sum==0)throw new IOException("Missing saves or oversized fixture");
        Storage.RequireSpace(work,sum*3);
        using var job=new Job(_=>{});
        string temp=Fixture(work);
        try{
            var detached=new Library(temp,AsaInstall.Id);
            Directory.CreateDirectory(Path.Combine(detached.Game,AsaInstall.Packages));
            var exe=Path.Combine(detached.Game,AsaCatalog.Exe);
            Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
            File.WriteAllText(exe,"inert fixture");
            File.WriteAllText(detached.Acf,Handover.Metadata(PatchIndex.Installed(client,game,default),Case27.Owner));
            var server=Path.Combine(detached.Apps,"common",AsaServer.Folder);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(server,AsaServer.Binary))!);
            File.WriteAllText(Path.Combine(server,AsaServer.Binary),"inert server fixture");
            File.WriteAllText(Path.Combine(detached.Apps,"appmanifest_2430930.acf"),"\"AppState\" { \"appid\" \"2430930\" \"installdir\" \""+
                AsaServer.Folder+"\" \"StateFlags\" \"4\" \"buildid\" \"1\" }");
            int verified=0;
            foreach(var target in candidates){
                var area=target.Area with{Lib=detached};
                area.Validate();
                Assert(area.Source.StartsWith(temp+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),"all writes stay in scratch case");
                var files=new Dictionary<string,(FileIdentity Stamp,byte[] Hash)>();
                var options=new EnumerationOptions{RecurseSubdirectories=true,IgnoreInaccessible=false,MaxRecursionDepth=8,AttributesToSkip=FileAttributes.ReparsePoint};
                foreach(var input in new DirectoryInfo(target.Area.Source).EnumerateFiles("*",options)){
                    if(AsaInstall.Active())throw new IOException("Game became busy");
                    var key=Path.GetRelativePath(target.Area.Source,input.FullName);PathRules.CheckRelative(key);
                    PathRules.CheckNoLinks(input.FullName);
                    var dest=PathRules.FileUnder(area.Source,key);PathRules.CheckNoLinks(dest);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    using var source=new FileStream(input.FullName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
                    var id=Storage.EnsureLocation(source.SafeFileHandle,input.FullName);
                    var hash=SHA256.HashData(source);source.Position=0;
                    using(var writer=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None))source.CopyTo(writer);
                    if(Storage.Identify(source.SafeFileHandle)!=id)throw new IOException("Input changed");
                    files.Add(key,(id,hash));
                }
                Assert(files.Count==target.Count&&files.Values.Sum(x=>x.Stamp.Size)==target.Bytes,"complete copy");
                var snapshot=AsaWorlds.Create(area,job);
                AsaWorlds.Verify(snapshot,job);
                string probe=Path.Combine(area.Source,Guid.NewGuid().ToString("N")+".arkbak");
                using(var file=new FileStream(probe,FileMode.CreateNew,FileAccess.Write))file.WriteByte(3);
                var previous=AsaWorlds.Restore(snapshot,job)??throw new IOException("Expected recovery copy");
                AsaWorlds.Verify(previous,job);
                Assert(!File.Exists(probe)&&previous.Count==target.Count+1,"restore kept displaced data");
                foreach(var (name,proof) in files){
                    using var restored=SingleFile.OpenStable(PathRules.FileUnder(area.Source,name));
                    var path=PathRules.FileUnder(target.Area.Source,name);
                    using var original=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
                    Assert(Storage.EnsureLocation(original.SafeFileHandle,path)==proof.Stamp&&
                        SHA256.HashData(restored).SequenceEqual(proof.Hash)&&SHA256.HashData(original).SequenceEqual(proof.Hash),"SHA-256 and original file identity");
                    verified++;
                }
                Console.WriteLine($"Verified {area.Folder}, {target.Count} files with {target.Bytes} bytes");
            }
            Assert(PatchLedger.Digest(game.Lib.Acf)==marker,"original ACF");
            Console.WriteLine($"PASS world restore for {candidates.Length} groups, {verified} files, {sum} bytes. Original identities and hashes verified.");
        }finally{EndFixture(work,temp);}
    }
}
