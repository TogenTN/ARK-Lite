namespace ArkLite;

/// <summary>Skip aligned, all-zero extents of a Steam-verified block in a new, private download.</summary>
internal static class SparseStream
{
    internal const int Unit=65536;
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool DeviceIoControl(SafeFileHandle handle,uint code,IntPtr input,uint inSize,IntPtr output,uint outSize,out uint bytes,IntPtr overlap);
    [StructLayout(LayoutKind.Sequential)]
    struct ZeroRange {public long Start,End;}
    [DllImport("kernel32.dll",EntryPoint="DeviceIoControl",SetLastError=true)]
    static extern bool ClearRange(SafeFileHandle handle,uint code,ref ZeroRange input,uint inSize,IntPtr output,uint outSize,out uint bytes,IntPtr overlap);

    internal static bool Create(string path)
    {
        using var file=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,1);
        Storage.EnsureLocation(file.SafeFileHandle,path);
        return DeviceIoControl(file.SafeFileHandle,0x900C4,IntPtr.Zero,0,IntPtr.Zero,0,out _,IntPtr.Zero);
    }
    // The first and last partial units are kept. Never round outwards.
    internal static List<(int Start,int End)>? ZeroBlocks(ReadOnlySpan<byte> data,long offset)
    {
        List<(int Start,int End)>? runs=null;
        int start=-1;
        int i=(int)((Unit-offset%Unit)%Unit);
        for(;i<=data.Length-Unit;i+=Unit){
            if(!data.Slice(i,Unit).ContainsAnyExcept((byte)0)){if(start<0)start=i;}
            else if(start>=0){(runs??=[]).Add((start,i));start=-1;}
        }
        if(start>=0)(runs??=[]).Add((start,i));
        return runs;
    }
    internal static async ValueTask<long> WriteAsync(SafeFileHandle file,ReadOnlyMemory<byte> bytes,long offset,long prior,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // A failed hash on resume may indicate stale nonzero bytes. Always overwrite that block in full.
        var runs=offset>=prior?ZeroBlocks(bytes.Span,offset):null;
        int pos=0;long leftEmpty=0;
        if(runs!=null)foreach(var span in runs){
            if(span.Start>pos)await RandomAccess.WriteAsync(file,bytes[pos..span.Start],offset+pos,ct);
            pos=span.End;leftEmpty+=span.End-span.Start;
        }
        if(pos<bytes.Length)await RandomAccess.WriteAsync(file,bytes[pos..],offset+pos,ct);
        return leftEmpty;
    }

    // A replacement needs to clear previously nonzero data too. Unlike a fresh
    // download, simply omitting a write is not enough to create the requested bytes.
    internal static void WriteReplacement(FileStream file,long offset,ReadOnlySpan<byte> data)
    {
        if(offset<0||checked(offset+data.Length)>file.Length||!file.CanWrite)throw new InvalidDataException();
        int pos=0;
        var runs=ZeroBlocks(data,offset);
        if(runs!=null)foreach(var (start,end) in runs){
            if(start>pos)RandomAccess.Write(file.SafeFileHandle,data[pos..start],offset+pos);
            var span=new ZeroRange{Start=offset+start,End=offset+end};
            if(!ClearRange(file.SafeFileHandle,0x980c8,ref span,16,IntPtr.Zero,0,out _,IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            pos=end;
        }
        if(pos<data.Length)RandomAccess.Write(file.SafeFileHandle,data[pos..],offset+pos);
    }
    internal static long Reclaim(FileStream file,byte[] expected,bool restore,Job job,Action<long> progress,Action checkIdle)
    {
        if(expected.Length!=20||!file.CanWrite||!file.CanRead)throw new InvalidDataException();
        long length=file.Length;
        var handle=file.SafeFileHandle;
        byte[] block=new byte[4<<20];
        var holes=new List<(long Start,int Size)>();
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        void Read(long position,int count)
        {
            for(int n=0;n<count;){
                int amount=RandomAccess.Read(handle,block.AsSpan(n,count-n),position+n);
                if(amount==0)throw new EndOfStreamException();
                n+=amount;
            }
        }
        for(long pos=0;pos<length;pos+=block.Length){
            job.WaitAsync().GetAwaiter().GetResult();
            int n=(int)Math.Min(block.Length,length-pos);
            job.Pace(n);Read(pos,n);
            hash.AppendData(block,0,n);
            var intervals=ZeroBlocks(block.AsSpan(0,n),pos);
            if(intervals!=null)foreach(var span in intervals)holes.Add((pos+span.Start,span.End-span.Start));
            if(job.Due)progress(pos+n);
        }
        if(!hash.GetHashAndReset().AsSpan().SequenceEqual(expected))
            throw new InvalidDataException(L.S("Контрольная сумма не совпала. Выполни проверку файлов ARK в Steam."));
        job.WaitAsync().GetAwaiter().GetResult();
        if(holes.Count==0)return 0;
        checkIdle();
        long touched=0;
        // The caller holds the exclusive file handle throughout the scan, edit and verification.
        foreach(var (start,count) in holes){
            if((touched&0x3ffffff)==0)progress(length);
            Read(start,count);
            if(block.AsSpan(0,count).ContainsAnyExcept((byte)0))throw new IOException(L.S("Файл изменился. Повтори анализ."));
            if(restore)RandomAccess.Write(handle,block.AsSpan(0,count),start);
            else{
                var span=new ZeroRange{Start=start,End=start+count};
                if(!ClearRange(handle,0x980c8,ref span,16,IntPtr.Zero,0,out _,IntPtr.Zero))throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            touched+=count;
        }
        file.Flush(true);
        for(long pos=0;pos<length;pos+=block.Length){
            int n=(int)Math.Min(block.Length,length-pos);
            Read(pos,n);hash.AppendData(block,0,n);
            if(job.Due)progress(length+pos+n);
        }
        if(file.Length!=length||!hash.GetHashAndReset().AsSpan().SequenceEqual(expected))
            throw new InvalidDataException(L.S("Контрольная сумма не совпала. Выполни проверку файлов ARK в Steam."));
        return touched;
    }
}
