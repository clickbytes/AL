using System.Diagnostics;
using AL.Session.Contracts;

namespace AL.Desktop;

// Collects the readings of one run: history samples (merged by timestamp) and active process counts.
internal static class StressMonitor
{
    internal static async Task<StressObservation> CollectAsync(StressSpec spec, long start,
        Func<IReadOnlyList<TerminalResourceSample>> history,
        Func<CancellationToken, Task<TerminalResourceSnapshot>> snapshot,
        TerminalResourceSnapshot? baseline, TimeSpan duration, TimeSpan interval, CancellationToken cancellation)
    {
        var samples = new SortedDictionary<long, TerminalResourceSample>();
        var processes = new List<ProcessReading>();
        var limits = baseline is null ? new StressObservedLimits() : StressObservation.LimitsOf(baseline);
        Record(baseline, start - 1);
        var end = start + (long)(duration.TotalSeconds * Stopwatch.Frequency);
        do
        {
            foreach (var sample in history()) samples[sample.Timestamp] = sample;
            try
            {
                var reading = await snapshot(cancellation).ConfigureAwait(true);
                Record(reading, Stopwatch.GetTimestamp());
                if (limits is { MemoryBytes: null, Processes: null }) limits = StressObservation.LimitsOf(reading);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // A missed process reading only thins the series; the verdict reports a series that is too thin.
            }
            await Task.Delay(interval, cancellation).ConfigureAwait(true);
        }
        while (Stopwatch.GetTimestamp() < end);
        foreach (var sample in history()) samples[sample.Timestamp] = sample;
        return new(spec, start, [.. samples.Values], processes, limits);

        void Record(TerminalResourceSnapshot? reading, long timestamp)
        {
            if (reading?.ActiveProcesses is { State: ResourceReadingState.Known, Value: { } count })
                processes.Add(new(timestamp, count));
        }
    }
}
