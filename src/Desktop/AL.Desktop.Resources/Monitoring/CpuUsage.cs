namespace AL.Desktop;

internal static class CpuUsage
{
    internal static readonly TimeSpan MinimumInterval = TimeSpan.FromMilliseconds(250);
    internal static readonly TimeSpan MaximumInterval = TimeSpan.FromSeconds(10);

    // CPU time in 100 ns units over elapsed wall time, as basis points of total host capacity.
    internal static double? BasisPoints(long previousCpu, long currentCpu, TimeSpan elapsed, int processors)
    {
        if (currentCpu < previousCpu || elapsed < MinimumInterval || elapsed > MaximumInterval || processors <= 0)
            return null;
        return (currentCpu - previousCpu) / (double)elapsed.Ticks * 10_000 / processors;
    }
}
