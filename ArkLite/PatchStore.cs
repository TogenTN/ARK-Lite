namespace ArkLite.Delta;

// Work files are identified by their NTFS file IDs. Never follow a junction,
// hard link or user-provided path into the folder that stores rollback bytes.
internal sealed class PatchStore(string source,string cache,string log,Stamp sourceId,Stamp cacheId,Stamp logId)
{
    internal enum Part { Copy, Cache, Log }
    internal long Free=>Storage.Free(source);
    internal long Rounded(long bytes)=>Storage.Round(bytes,Storage.Cluster(source));
    internal string Name(Part part)=>part switch{
        Part.Copy=>source,Part.Cache=>cache,Part.Log=>log,_=>throw new ArgumentOutOfRangeException(nameof(part))
    };
    internal static Stamp Identity(FileStream file,string path)
    {
        var id=Storage.EnsureLocation(file.SafeFileHandle,path);
        return new(id.Volume,id.Id);
    }
    internal static IOException Changed()=>new(L.S("Файл изменился. Повтори анализ."));
    internal static FileStream At(string path,Stamp? expect=null,bool create=false,bool readOnly=false,bool sequential=false)
    {
        PathRules.CheckNoLinks(path);
        if(!create&&!readOnly&&(File.GetAttributes(path)&(FileAttributes.ReadOnly|FileAttributes.Compressed|FileAttributes.Encrypted))!=0)
            throw Changed();
        var result=new FileStream(path,create?FileMode.CreateNew:FileMode.Open,readOnly?FileAccess.Read:FileAccess.ReadWrite,
            readOnly?FileShare.Read:FileShare.None,1,sequential?FileOptions.SequentialScan:FileOptions.RandomAccess);
        try{
            var actual=Identity(result,path);
            if(expect.HasValue && expect.Value!=actual)throw Changed();
            return result;
        }catch{result.Dispose();throw;}
    }
    internal FileStream Open(Part part)=>At(Name(part),part switch{
        Part.Copy=>sourceId,Part.Cache=>cacheId,Part.Log=>logId,_=>throw Changed()
    });
    [StructLayout(LayoutKind.Sequential)]
    struct Standard {public long Allocated,End;public uint Links;public byte Pending,Directory;}
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetFileInformationByHandleEx(SafeFileHandle handle,int kind,out Standard data,uint length);
    internal static long Allocation(FileStream file)
    {
        if(!GetFileInformationByHandleEx(file.SafeFileHandle,1,out var data,(uint)Marshal.SizeOf<Standard>()))throw new Win32Exception();
        return data.Allocated;
    }
}
