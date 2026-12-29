using System.Buffers.Binary;

namespace ArkLite;

// FILE_ID_EXTD_DIR_INFO. Get each directory in batches. Nothing in this enumeration opens a file for writing.
// Callers discard the entire batch on a failed query and fall back to DirectoryInfo.
internal sealed class DirectoryIndex
{
    [DllImport("kernel32.dll",ExactSpelling=true,CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string name,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
    [DllImport("kernel32.dll",ExactSpelling=true,SetLastError=true)]
    static extern bool GetFileInformationByHandleEx(SafeFileHandle handle,int infoClass,[Out]byte[] buffer,uint length);

    internal readonly record struct Item(string Name,FileAttributes Attr,long Length,long Disk,long Modified,ulong Id,uint Tag);
    readonly byte[] buffer=new byte[65536];
    internal readonly List<Item> Items=new(128);
    internal void Read(string path)
    {
        if(List(path))return;
        // Discard incomplete native batches and ask the framework to enumerate
        // from the beginning. Disk = -1 forces a per-file allocation query.
        Items.Clear();
        foreach(var data in new DirectoryInfo(path).EnumerateFileSystemInfos()){
            long length=data is FileInfo fi?fi.Length:0;
            Items.Add(new(data.Name,data.Attributes,length,-1,0,0,0));
        }
    }
    internal static Delta.Stamp FolderIdentity(string path)
    {
        PathRules.CheckNoLinks(path);
        using var h=CreateFileW(Storage.Long(path),1,7,IntPtr.Zero,3,0x02200000,IntPtr.Zero);
        if(h.IsInvalid)throw new Win32Exception(Marshal.GetLastWin32Error());
        var id=Storage.EnsureLocation(h,path);
        return new(id.Volume,id.Id);
    }
    internal bool List(string path)
    {
        Items.Clear();
        using var handle=CreateFileW(Storage.Long(path),1,7,IntPtr.Zero,3,0x02200000,IntPtr.Zero);
        if(handle.IsInvalid)return false;
        int mode=20;
        while(GetFileInformationByHandleEx(handle,mode,buffer,(uint)buffer.Length)){
            mode=19;
            int pos=0;
            while(true){
                if(pos>buffer.Length-88)return false;
                ReadOnlySpan<byte> b=buffer.AsSpan(pos);
                uint next=BinaryPrimitives.ReadUInt32LittleEndian(b);
                int len=BinaryPrimitives.ReadInt32LittleEndian(b[60..]);
                if(len<2||len>510||(len&1)!=0||len>b.Length-88)return false;
                var name=MemoryMarshal.Cast<byte,char>(b.Slice(88,len));
                if(!name.SequenceEqual(".")&&!name.SequenceEqual("..")){
                    if(name.IndexOfAny('\\','/',':')>=0 || name.Contains('\0'))return false;
                    Items.Add(new Item(name.ToString(),(FileAttributes)BinaryPrimitives.ReadUInt32LittleEndian(b[56..]),
                        BinaryPrimitives.ReadInt64LittleEndian(b[40..]),BinaryPrimitives.ReadInt64LittleEndian(b[48..]),
                        BinaryPrimitives.ReadInt64LittleEndian(b[24..]),BinaryPrimitives.ReadUInt64LittleEndian(b[72..]),
                        BinaryPrimitives.ReadUInt32LittleEndian(b[68..])));
                }
                if(next==0)break;
                if(next<88+len||next>b.Length-88||(next&7)!=0)return false;
                pos+=checked((int)next);
            }
        }
        return Marshal.GetLastWin32Error()==18; // ERROR_NO_MORE_FILES
    }
}
