using System.Diagnostics;

namespace AL.Desktop;

internal static class ResourceFreshness
{
    private static readonly TimeSpan CurrentReadingLifetime = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan AggregateLifetime = TimeSpan.FromSeconds(10);

    internal static bool IsCurrent(long sampledAt, long now) =>
        now >= sampledAt && Stopwatch.GetElapsedTime(sampledAt, now) <= CurrentReadingLifetime;

    internal static bool IsAggregateCurrent(long sampledAt, long now) =>
        now >= sampledAt && Stopwatch.GetElapsedTime(sampledAt, now) <= AggregateLifetime;
}
