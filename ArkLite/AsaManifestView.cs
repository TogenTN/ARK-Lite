using ProtoBuf;
using SteamKit2;
using SteamKit2.Internal;

namespace ArkLite;

// File-level view of a local Steam manifest. A menu needs filenames, sizes,
// flags and digests, not hundreds of thousands of chunk objects. The actual
// update, download and integrity check still use SteamKit's full manifests.
// Field numbers match ContentManifestPayload.FileMapping in SteamKit 3.5.
internal sealed record AsaManifestView(uint Depot,ulong Manifest,DateTime Created,List<AsaManifestView.Row> Files)
{
    [ProtoContract]
    internal sealed class Row
    {
        [ProtoMember(1)] public string FileName {get;set;}="";
        [ProtoMember(2)] public ulong TotalSize {get;set;}
        [ProtoMember(3)] public uint FileFlags {get;set;}
        [ProtoMember(5)] public byte[]? FileHash {get;set;}
        [ProtoMember(7)] public string? LinkTarget {get;set;}
        internal EDepotFileFlag Flags=>(EDepotFileFlag)FileFlags;
    }
    const uint Payload=0x71F617D0,Metadata=0x1F4812BE,Signature=0x1B81B817,End=0x32C415AB;
    internal static AsaManifestView? Read(Stream stream,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var reader=new BinaryReader(stream,Encoding.UTF8,true);
        if(reader.ReadUInt32()!=Payload){
            // SteamKit also supports legacy binary manifests.
            stream.Position=0;
            var full=DepotManifest.Deserialize(stream);
            if(full.FilenamesEncrypted||full.Files is not {Count:>0 and <150000})return null;
            return new(full.DepotID,full.ManifestGID,full.CreationTime,full.Files.Select(f=>new Row{
                FileName=f.FileName,TotalSize=f.TotalSize,FileFlags=(uint)f.Flags,FileHash=f.FileHash,LinkTarget=f.LinkTarget
            }).ToList());
        }
        int Length(){
            int length=reader.ReadInt32();
            if(length<0||length>stream.Length-stream.Position)throw new InvalidDataException();
            return length;
        }
        int size=Length();
        if(size==0)return null;
        long stop=stream.Position+size;
        var rows=new List<Row>();
        var state=ProtoReader.State.Create(stream,ProtoBuf.Meta.RuntimeTypeModel.Default,null,size);
        try{
            int field;
            while((field=state.ReadFieldHeader())!=0){
                ct.ThrowIfCancellationRequested();
                if(field!=1){state.SkipField();continue;}
                if(rows.Count>=149999)return null;
                rows.Add(state.ReadMessage<Row>(null!));
            }
        }finally{state.Dispose();}
        if(rows.Count==0||stream.Position!=stop||reader.ReadUInt32()!=Metadata)return null;
        int metadataSize=Length();
        if(metadataSize==0)return null;
        var meta=Serializer.Deserialize<ContentManifestMetadata>(stream,length:metadataSize);
        if(meta.filenames_encrypted||reader.ReadUInt32()!=Signature)return null;
        int signatureSize=Length();
        if(signatureSize>0)_=Serializer.Deserialize<ContentManifestSignature>(stream,length:signatureSize);
        if(reader.ReadUInt32()!=End||stream.Position!=stream.Length)return null;
        ct.ThrowIfCancellationRequested();
        return new(meta.depot_id,meta.gid_manifest,DateTimeOffset.FromUnixTimeSeconds(meta.creation_time).UtcDateTime,rows);
    }
}
