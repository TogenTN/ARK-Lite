using System.Security.Cryptography;
using System.Text;

namespace ArkLite.Delta;

// Steam SHA-1 identifiers are interoperability checks. They are not a trust decision.
// Only contiguous layouts are accepted. No filename supplied by a manifest is a write path.
internal readonly record struct Block(long Offset, int Size, string Hash, int Wire=0)
{
    public long End => checked(Offset + Size);
    public static string Id(ReadOnlySpan<byte> data) => Convert.ToHexString(SHA1.HashData(data));
    public void Verify(ReadOnlySpan<byte> data)
    {
        Span<byte> digest=stackalloc byte[20];
        Span<char> text=stackalloc char[40];
        if(data.Length!=Size||SHA1.HashData(data,digest)!=20||!Convert.TryToHexString(digest,text,out int count)||
            count!=40||!text.SequenceEqual(Hash))
            throw new InvalidDataException(L.S("Данные не совпали с проверочной суммой. Запись остановлена."));
    }
}

internal sealed record Layout(long Length, string Digest, Block[] Blocks)
{
    internal const int MaxBlock = 16 << 20;
    static readonly System.Buffers.SearchValues<char> HexDigits=System.Buffers.SearchValues.Create("0123456789ABCDEF");
    internal void Validate()
    {
        static bool Valid(string s) => s is {Length:40} && !s.AsSpan().ContainsAnyExcept(HexDigits);
        if (Length < 0 || Length > (2L<<40) || Blocks.Length > 2_000_000 || !Valid(Digest))
            throw new InvalidDataException(L.S("Сбой проверки списка файлов."));
        long position=0;
        foreach (var block in Blocks) {
            if (block.Offset!=position || block.Size is <=0 or >MaxBlock || !Valid(block.Hash) || block.Wire<0)
                throw new InvalidDataException(L.S("Сбой проверки списка файлов."));
            position=block.End;
        }
        if (position!=Length) throw new InvalidDataException(L.S("Сбой проверки списка файлов."));
    }
    internal int At(long offset)
    {
        int lo=0,hi=Blocks.Length;
        while (lo<hi) {
            int mid=lo+(hi-lo)/2;
            if (Blocks[mid].End<=offset) lo=mid+1; else hi=mid;
        }
        return lo;
    }
}

// A value can have many occurrences. At a cut, the rightmost old occurrence and
// the leftmost new one give the widest possible choice of a surviving source.
internal sealed class Value(string hash,int size)
{
    internal string Hash {get;}=hash;
    internal int Size {get;}=size;
    internal Block? Old, New;
    internal long Anchor=-1, Slot=-1;
    internal int First=-1, Last=-1;
    internal bool UniqueSide => Old==null || New==null;
    internal Block Example => (Old??New)!.Value;
    // Do not depend on any bytes in [left,right) while a window is being replaced.
    internal (bool Cache,long Offset) Locate(long left,long right)
    {
        if(Anchor>=0)return (false,Anchor);
        if(!UniqueSide) {
            if(New!.Value.End<=left)return (false,New.Value.Offset);
            if(Old!.Value.Offset>=right)return (false,Old.Value.Offset);
        }
        if(Slot<0)throw PatchLedger.Damaged();
        return (true,Slot);
    }
    internal void Add(Block block,bool old)
    {
        if(block.Size!=Size) throw new InvalidDataException(L.S("Сбой проверки списка файлов."));
        if(old) Old=block; else New??=block;
    }
}

internal sealed class Plan
{
    internal const int Window=32<<20;
    internal Layout Before {get;}
    internal Layout After {get;}
    internal int Width {get;}
    internal int Steps {get;}
    internal long Length => Math.Max(Before.Length,After.Length);
    internal long Growth => Math.Max(0,After.Length-Before.Length);
    internal long Fixed {get;}
    internal long Moved {get;}
    internal long Incoming => After.Length-Fixed-Moved;
    internal long Undo {get;}
    internal long Redo {get;}
    internal long Wire {get;}
    internal long Scratch {get;}
    internal long Permanent => checked(Undo+Redo);
    internal long Vault => checked(Permanent+Scratch);
    internal long Extra => checked(Growth+Vault+StateLog.Bytes);
    internal long Written => After.Length-Fixed;
    internal int BufferSize {get;}
    internal byte[] Seal {get;}
    internal Dictionary<string,Value> Values {get;}=new(StringComparer.Ordinal);
    internal HashSet<long> Keep {get;}=[];
    internal Dictionary<int,List<Value>> Start {get;}=[];
    internal Dictionary<int,List<Value>> End {get;}=[];
    internal bool WorthIt => Extra<After.Length;

    internal Plan(Layout before,Layout after,int width=Window)
    {
        if (width is <4096 or >268435456 || width%4096!=0) throw new ArgumentOutOfRangeException(nameof(width));
        before.Validate(); after.Validate();
        Before=before; After=after; Width=width;
        Steps=checked((int)((Length+width-1)/width));
        if(Steps>4_000_000) throw new InvalidDataException(L.S("Сбой проверки списка файлов."));
        Values.EnsureCapacity(Math.Min(500000,Math.Max(before.Blocks.Length,after.Blocks.Length)));
        foreach(var (layout,old) in new[]{(before,true),(after,false)}) {
            foreach(var b in layout.Blocks) {
                if(!Values.TryGetValue(b.Hash,out var value)) Values.Add(b.Hash,value=new(b.Hash,b.Size));
                value.Add(b,old);
                BufferSize=Math.Max(BufferSize,b.Size);
            }
        }
        int i=0;
        foreach(var b in after.Blocks) {
            while(i<before.Blocks.Length && before.Blocks[i].Offset<b.Offset)i++;
            var value=Values[b.Hash];
            if(i<before.Blocks.Length && before.Blocks[i].Offset==b.Offset && before.Blocks[i].Hash==b.Hash) {
                Keep.Add(b.Offset);
                value.Anchor=b.Offset; Fixed+=b.Size;
            } else if(value.Old!=null) Moved+=b.Size;
        }
        // Permanent slots keep discarded data for rollback and incoming bytes for offline retry.
        var slots=new List<Value>();
        // Only permanent slots depend on hash ordering. Scratch slots have
        // their own complete ordering by size, interval and hash below.
        var permanent=new List<Value>();
        foreach(var v in Values.Values) {
            if(v.Anchor>=0) continue;
            if(v.UniqueSide){permanent.Add(v);continue;}
            int a=(int)(v.Old!.Value.Offset/width), b=(int)((v.New!.Value.End-1)/width);
            if(a>b) continue; // always readable in at least one untouched region
            v.First=a; v.Last=b; slots.Add(v);
        }
        permanent.Sort(static (a,b)=>string.CompareOrdinal(a.Hash,b.Hash));
        foreach(var v in permanent){
            if(v.New==null){v.Slot=Undo;Undo+=v.Size;}
            else{v.Slot=Redo;Redo+=v.Size;Wire+=v.New.Value.Wire;}
        }
        foreach(var v in permanent) if(v.Old==null) v.Slot+=Undo;
        // An interval [a,b] includes both endpoints. Never reuse a slot while either
        // direction could still need it, including the window currently being written.
        foreach(var bucket in slots.GroupBy(v=>checked(v.Size<=65536?(v.Size+1023)/1024*1024:(v.Size+65535)/65536*65536)).OrderBy(g=>g.Key)) {
            var occupied=new PriorityQueue<long,(int,long)>();
            var available=new Stack<long>();
            foreach(var v in bucket.OrderBy(x=>x.First).ThenBy(x=>x.Last).ThenBy(x=>x.Hash,StringComparer.Ordinal)) {
                while(occupied.TryPeek(out _,out var stop)&&stop.Item1<v.First)
                    available.Push(occupied.Dequeue());
                if(available.Count>0) v.Slot=available.Pop();
                else {v.Slot=Vault;Scratch+=bucket.Key;}
                occupied.Enqueue(v.Slot,(v.Last,v.Slot));
                Add(Start,v.First,v); Add(End,v.Last,v);
            }
        }
        Seal=Fingerprint();
    }
    static void Add(Dictionary<int,List<Value>> steps,int at,Value v)
    {
        if(!steps.TryGetValue(at,out var rows)) steps.Add(at,rows=[]);
        rows.Add(v);
    }
    // The identifier covers the layout and actual slot assignments, not just a file name or build number.
    byte[] Fingerprint()
    {
        using var hash=SHA256.Create();
        using var sink=new CryptoStream(Stream.Null,hash,CryptoStreamMode.Write);
        using var buffered=new BufferedStream(sink,65536);
        using var data=new BinaryWriter(buffered,Encoding.UTF8,true);
        Span<byte> id=stackalloc byte[20];
        data.Write("ARK Lite / offline patch / 1"); data.Write(Width);data.Write(Vault);
        foreach(var layout in new[]{Before,After}) {
            data.Write(layout.Length);data.Write(layout.Digest);data.Write(layout.Blocks.Length);
            foreach(var b in layout.Blocks) {
                if(Convert.FromHexString(b.Hash,id,out _,out int written)!=System.Buffers.OperationStatus.Done||written!=20)
                    throw new InvalidDataException(L.S("Сбой проверки списка файлов."));
                data.Write(b.Offset);data.Write(b.Size);data.Write(id);
                data.Write(Values[b.Hash].Slot);
            }
        }
        data.Flush();sink.FlushFinalBlock();
        return hash.Hash!;
    }
}
