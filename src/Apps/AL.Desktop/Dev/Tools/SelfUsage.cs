using System.Diagnostics;
using System.Globalization;

namespace AL.Desktop;

internal readonly record struct SelfUsageSample(long ManagedBytes, long WorkingSetBytes, int Handles, int Threads);

// Reads the resource use of the AL desktop process itself.
internal static class SelfUsageProbe
{
    internal static SelfUsageSample Read()
    {
        using var process = Process.GetCurrentProcess();
        return new(GC.GetTotalMemory(false), process.WorkingSet64, process.HandleCount, process.Threads.Count);
    }
}

// Keeps the first sample of a session as a baseline and describes later samples against it.
internal sealed class SelfUsageTracker
{
    private SelfUsageSample? baseline;

    internal bool HasBaseline => baseline is not null;

    // Measures with the stored baseline; the first measurement becomes the baseline (all deltas zero).
    internal string Describe(SelfUsageSample current)
    {
        var start = baseline ??= current;
        return $"AL self: managed {Bytes(current.ManagedBytes)} ({Delta(current.ManagedBytes - start.ManagedBytes)})" +
            $" · working set {Bytes(current.WorkingSetBytes)} ({Delta(current.WorkingSetBytes - start.WorkingSetBytes)})" +
            $" · handles {current.Handles} ({Count(current.Handles - start.Handles)})" +
            $" · threads {current.Threads} ({Count(current.Threads - start.Threads)})";
    }

    // The next measurement starts a new baseline.
    internal void Reset() => baseline = null;

    internal static string Bytes(long value) =>
        (value / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB";

    internal static string Delta(long bytes) => bytes == 0 ? "±0" :
        (bytes > 0 ? "+" : "-") + (Math.Abs(bytes) / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB";

    internal static string Count(int change) => change == 0 ? "±0" : change.ToString("+0;-0", CultureInfo.InvariantCulture);
}
