using System.Diagnostics;
using AL.Session.Contracts;

namespace AL.Desktop;

internal readonly record struct ProcessReading(long Timestamp, int Count);

// Everything a verdict needs. Timestamps are Stopwatch ticks, like TerminalResourceSample.Timestamp.
// StartTimestamp is when the command was typed; the readings include baseline ones from before it.
internal sealed record StressObservation(StressSpec Spec, long StartTimestamp,
    IReadOnlyList<TerminalResourceSample> Samples, IReadOnlyList<ProcessReading> Processes,
    StressObservedLimits Limits)
{
    // Seconds since the command was typed (negative before it).
    internal double Seconds(long timestamp) => Stopwatch.GetElapsedTime(StartTimestamp, timestamp).TotalSeconds;

    internal static StressObservedLimits LimitsOf(TerminalResourceSnapshot snapshot) =>
        new(Smallest(snapshot.LocalMemoryBytes, snapshot.AncestorMemoryBytes),
            Smallest(snapshot.LocalProcesses, snapshot.AncestorProcesses));

    private static T? Smallest<T>(ResourceReading<T> first, ResourceReading<T> second) where T : struct, IComparable<T>
    {
        T? best = null;
        foreach (var reading in new[] { first, second })
            if (reading is { State: ResourceReadingState.Known, Value: { } value } && Comparer<T>.Default.Compare(value, default) > 0 &&
                (best is null || value.CompareTo(best.Value) < 0))
                best = value;
        return best;
    }
}

internal sealed record StressOutcome(bool Passed, string Summary);
