using System.Buffers.Binary;
using System.Security.Cryptography;

namespace ArkLite.Delta;

internal readonly record struct Stamp(uint Volume,ulong Index);
internal readonly record struct Step(long Serial,int Cut,int Pending)
{
    internal bool Prepared=>Pending>=0;
}

// A committed cut of k means [0,k*width) is new and [k*width,max) is old.
// A prepared window is recoverable in EITHER direction, even with a half-written copy.
internal sealed class StateLog(FileStream ledger,Plan plan,Stamp copy,Stamp cache)
{
    const int Page=4096;
    internal const int Bytes=2*Page;
    internal Step Current {get;private set;}
    readonly byte[] page=new byte[Page];
    byte[] Encode(Step s)
    {
        // Fixed-width record, zero-filled tail and digest have the exact v1 layout.
        // One writer owns this ledger and both durable writes complete before reuse.
        using var writer=new BinaryWriter(new MemoryStream(page,true));
        writer.Write("ARKPATCH/1"u8); writer.Write(plan.Seal);
        writer.Write(copy.Volume);writer.Write(copy.Index);writer.Write(cache.Volume);writer.Write(cache.Index);
        writer.Write(s.Serial);writer.Write(s.Cut);writer.Write(s.Pending);
        writer.Flush();
        SHA256.HashData(page.AsSpan(0,Page-32),page.AsSpan(Page-32));
        return page;
    }
    internal void Begin()
    {
        ledger.SetLength(Bytes);
        Save(new(1,0,-1));
    }
    internal void Load()
    {
        if(ledger.Length!=Bytes) throw Damaged();
        var states=new List<Step>(2);
        for(int slot=0;slot<2;slot++) {
            byte[] bytes=new byte[Page]; ledger.Position=slot*Page;ledger.ReadExactly(bytes);
            int pos="ARKPATCH/1"u8.Length+32+2*(4+8);
            var s=new Step(BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(pos)),
                BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(pos+8)),
                BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(pos+12)));
            if(s.Serial<=0 || s.Cut<0 || s.Cut>plan.Steps ||
                s.Pending< -1 || s.Pending>=plan.Steps || s.Prepared && s.Pending!=s.Cut && s.Pending!=s.Cut-1 ||
                !bytes.AsSpan().SequenceEqual(Encode(s)))continue;
            states.Add(s);
        }
        if(states.Count==0)throw Damaged();
        if(states.Count==1||states[0]==states[1]){Current=states[0];return;}
        var newest=states.MaxBy(s=>s.Serial);var older=states.MinBy(s=>s.Serial);
        if(newest.Serial-older.Serial!=1)throw Damaged();
        if(newest.Prepared==older.Prepared ||
            (newest.Prepared ? newest.Cut!=older.Cut :
            newest.Cut!=older.Pending && newest.Cut!=older.Pending+1)) throw Damaged();
        Current=newest;
    }
    static InvalidDataException Damaged()=>PatchLedger.Damaged();
    internal void Prepare(int index) => Save(new(checked(Current.Serial+1),Current.Cut,index));
    internal void Commit(int cut) => Save(new(checked(Current.Serial+1),cut,-1));
    void Save(Step next)
    {
        // Do not touch the data window (or recycle a slot) until both copies are durable.
        // Between the two flushes either the previous or next cut remains recoverable.
        var encoded=Encode(next);
        for(int slot=0;slot<2;slot++){
            ledger.Position=slot*Page;ledger.Write(encoded);ledger.Flush(true);
        }
        Current=next;
    }
}
