namespace ArkLite;

// Targets count bytes saved since the user set the goal. A fresh scan supplies
// the credit on resume. Never use the total saving from older jobs as progress.
internal sealed record SpaceGoal(long Requested, long Baseline, PackMode Mode, int Floor)
{
    internal bool Valid => Requested is > 0 and <= 100_000_000_000_000 && Baseline >= 0 &&
        Catalog.Modes.Contains(Mode) && (Floor == 0 || Mode == PackMode.Fast && ExpressScope.Valid(Floor));

    internal long Credit(Scan state) => Math.Clamp(state.Saved - Baseline, 0, Requested);
    internal static long? Parse(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        return decimal.TryParse(input.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var gb) && gb is >= 0.001m and <= 100000m
            ? (long)Math.Ceiling(gb * 1_000_000_000m) : -1;
    }

    internal Meter Progress(string title, string file, long credit, long saved, int count)
    {
        long now = credit + saved;
        return new(title, file, Math.Min(Requested, now), Requested, now, count, Prior: credit);
    }
}

// Observations are scoped to the selected drive, mode and thresholds. Estimates
// exclude paused time. The catalogue is a fallback until a useful run is available.
internal sealed record PackReading(string Drive, PackMode Mode, int Floor, bool Quiet,
    long Bytes, long Saved, double Seconds, int Count)
{
    internal bool Fits(Scan scan, PackMode mode, bool quiet) =>
        string.Equals(Drive, scan.Install.Lib.Short, StringComparison.OrdinalIgnoreCase) &&
        Mode == mode && Floor == scan.MinimumMiB && Quiet == quiet &&
        Bytes >= 16L << 20 && Saved >= 0 && Saved <= Bytes && Count > 0 &&
        double.IsFinite(Seconds) && Seconds >= 0.2 && Seconds < 31 * 86400;
}

internal readonly record struct Forecast(long Saved, double Seconds, bool Observed)
{
    internal static Forecast Estimate(Scan scan, PackMode mode, bool quiet, PackReading? previous,
        long bytes, int count, long? target, DriveClass drive)
    {
        if (bytes <= 0 || count == 0) return default;
        bool observed = previous?.Fits(scan, mode, quiet) == true;
        var cfg = new Selection(scan.Install.Branch ?? Branch.PreAquatica, mode,
            scan.Install.Depots.Keys.Where(k => Catalog.Packs.Any(p => p.Depot == k)).ToArray());
        double ratio = observed ? previous!.Saved / (double)previous.Bytes :
            cfg.Raw > 0 ? 1 - cfg.Estimate / (double)cfg.Raw : .4;
        long possible = (long)(bytes * Math.Clamp(ratio, 0, 1));
        // A deliberately wide first-run planning range. After a run the
        // measured throughput includes verification, disk IO and journal work.
        double mib = mode switch { PackMode.Max => 10, PackMode.Smart => 24, PackMode.Fast => 65, _ => 40 };
        if (drive == DriveClass.Rotating) mib = Math.Min(mib, 30);
        if (quiet) mib *= .55;
        double seconds = observed ? previous!.Seconds * bytes / previous.Bytes :
            bytes / (mib * 1048576d) + count * (drive == DriveClass.Rotating ? .032 : .006);
        if (target is > 0 && possible > target)
            seconds *= (double)target.Value / possible;
        return new(possible, Math.Max(0.1, seconds), observed);
    }

    internal string Range()
    {
        if (Seconds <= 0) return "—";
        var low = Seconds * (Observed ? .75 : .5);
        var high = Seconds * (Observed ? 1.5 : 2);
        if (high <= 60) return L.S("До минуты");
        if (high < 7200)
            return L.F($"{Math.Max(1, (int)(low/60))}–{(int)Math.Ceiling(high/60)} мин");
        return L.F($"{low / 3600:0.#}–{high / 3600:0.#} ч");
    }
}
