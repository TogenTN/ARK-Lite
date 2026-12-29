using ArkLite;
using ArkLite.Delta;
using System.IO;
using ProtoBuf;
using SteamKit2.Internal;

internal static partial class Program
{
    // A detached Steam-like catalog with two public versions of each depot.
    static void QuoteChecks27(string root)
    {
        using var x=new Case27(root);
        var game=AsaInstall.Read(x.Lib)!;
        var cache=Directory.CreateDirectory(Path.Combine(x.Lib.Root,"depotcache")).FullName;
        var when=DateTime.UtcNow.AddHours(-1);
        string Pack(uint id,ulong gid)=>Path.Combine(cache,$"{id}_{gid}.manifest");
        foreach(var (plan,older) in new[]{(x.Set.After,true),(x.Set.Before,false)}){
            foreach(var depot in plan.Depots){
                uint id=depot.Pack.Depot;
                var body=new ContentManifestPayload();
                foreach(var file in plan.Files.Where(f=>f.Depot==id)){
                    var row=new ContentManifestPayload.FileMapping{
                        filename=file.Name,size=(ulong)file.Length,sha_content=file.Digest,sha_filename=new byte[20]};
                    foreach(var part in file.Chunks)
                        row.chunks.Add(new(){sha=part.ChunkID,offset=part.Offset,cb_original=part.UncompressedLength,cb_compressed=part.CompressedLength});
                    body.mappings.Add(row);
                }
                var info=new ContentManifestMetadata{depot_id=id,gid_manifest=depot.Gid,creation_time=older?100u:200u,
                    cb_disk_original=(ulong)depot.Size,cb_disk_compressed=(ulong)depot.Network};
                string path=Pack(id,depot.Gid);
                using(var writer=new BinaryWriter(File.Create(path))){
                    void Part<T>(uint marker,T data){
                        using var buffer=new MemoryStream();Serializer.Serialize(buffer,data);
                        writer.Write(marker);writer.Write((int)buffer.Length);writer.Write(buffer.ToArray());
                    }
                    Part(0x71F617D0,body);Part(0x1F4812BE,info);Part(0x1B81B817,new ContentManifestSignature{signature=new byte[16]});
                    writer.Write(0x32C415ABu);
                }
                File.SetLastWriteTimeUtc(path,older?when.AddHours(-1):when);
            }
        }
        var report=AsaCompare.Scan(game,x.Lib.Root,default);
        AsaEstimate Estimate()=>AsaAudit.Estimate(report,x.Lib.Root,default);
        var initial=Estimate();
        Assert(initial.Changed>0&&ReferenceEquals(initial,Estimate()),"stable quote reused");
        using var stop=new CancellationTokenSource();stop.Cancel();
        try{AsaAudit.Estimate(report,x.Lib.Root,stop.Token);throw new Exception("missed cancellation");}
        catch(OperationCanceledException){Assert(true,"check cancel on a hot quote");}
        foreach(var plan in new[]{x.Set.After,x.Set.Before}){
            var depot=plan.Depots[0];
            var path=Pack(depot.Pack.Depot,depot.Gid);
            var original=File.ReadAllBytes(path);
            var timestamp=File.GetLastWriteTimeUtc(path);
            var replacement=original.ToArray();
            replacement.AsSpan(0,4).Clear();
            File.WriteAllBytes(path,replacement);File.SetLastWriteTimeUtc(path,timestamp);
            Rejected(()=>Estimate(),"same-size corrupt historical or current input must invalidate quote");
            File.WriteAllBytes(path,original);File.SetLastWriteTimeUtc(path,timestamp);
            using(var locked=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.None))
                Rejected(()=>Estimate(),"locked manifest prevents reuse");
            Assert(initial==Estimate(),"estimate restored when files are readable");
        }
        Directory.CreateDirectory(game.Lib.Work);
        PatchIndex.SaveCurrent(game.Lib,x.Set.Before);
        var local=Estimate();
        Assert(initial==local&&!ReferenceEquals(initial,local)&&ReferenceEquals(local,Estimate()),"receipt presence included in quote");
        var acf=File.ReadAllText(game.Lib.Acf);
        File.WriteAllText(game.Lib.Acf,acf.Replace("\"100\"","\"101\""));
        Rejected(()=>Estimate(),"recheck installed build before returning a saved estimate");
    }
}
