namespace ArkLite;

// Only the reserve and immediate file work are hard limits on a streaming install.
// The catalog is a snapshot, so neither compression nor the next Steam patch is predictable.
internal readonly record struct InstallRoom(long After,long Recommended,long Free,bool Resume)
{
    internal long Gap=>Resume?0:Math.Max(0,Recommended-Free);
    internal static InstallRoom For(Selection selection,bool stream,long free,bool resume=false)
    {
        long after=selection.Estimate;
        long basis=stream?after:selection.Raw;
        long margin=stream&&!selection.Ascended?Math.Max(10*Storage.GiB,basis/6):10*Storage.GiB;
        return new(after,checked(basis+margin),Math.Max(0,free),resume);
    }
}

internal static class DiskRoom
{
    const long GB=1_000_000_000L;
    // Round a shortfall up, including a gap smaller than the precision of the display.
    internal static string Missing(long bytes)
    {
        if(bytes<=0)return Catalog.SimpleSize(0);
        long step=bytes>=GB?GB/100:1_000_000L;
        return (Math.Ceiling(bytes/(decimal)step)*step/(bytes>=GB?GB:1_000_000L)).ToString("0.##",L.Culture)
            +L.S(bytes>=GB?" ГБ":" МБ");
    }
    internal static bool TryAmount(string input,out long bytes)
    {
        bytes=0;
        string text=input.Trim().Replace(',','.');
        int dot=text.IndexOf('.');
        if(text.Length is 0 or >10 || dot==0 || dot==text.Length-1 || dot>=0&&text.Length-dot>4 ||
            !decimal.TryParse(text,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var gb)
            || gb<=0||gb>99999)return false;
        bytes=checked((long)(gb*GB));
        return true;
    }
    // Never infer required disk space from a download size or from BytesToStage.
    internal static long Shortfall(long required,long free,bool alreadyMissing,long baseline)=>
        Math.Max(0,checked(required+(alreadyMissing?baseline:0))-Math.Max(0,free));
    internal static string Goal(long bytes)=>(Math.Ceiling(bytes/1_000_000m)/1000m).ToString("0.###",L.Culture);
    internal static string Low(string drive,long missing)=>
        L.F($"На {drive} освободи ещё {Missing(missing)} для текущего шага.");
}
