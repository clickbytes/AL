using System.Diagnostics;
using AL.Session.Contracts;

namespace AL.Desktop;

internal readonly record struct TabCpuTarget(Guid Generation, Guid Session, long StartedUtcTicks);

internal readonly record struct TabCpuReading(double Usage, int Limit)
{
    internal double Fraction => Math.Clamp(Usage / Limit, 0, 1);
}

internal readonly record struct TerminalResourceSample(long Timestamp, int? CpuBasisPoints,
    ulong? CurrentCommitBytes, int? AppliedCpuBasisPoints, ulong? PeakJobMemoryBytes = null);

internal static class CpuUsage
{
    internal static double BasisPoints(long cpuTicks, long elapsedTicks, int processorCount) =>
        elapsedTicks > 0 && processorCount > 0
            ? cpuTicks / (double)elapsedTicks * 10_000 / processorCount
            : 0;
}

internal sealed class TabCpuSampler
{
    private sealed record Sample(long Cpu, long Timestamp, int Limit, TabCpuReading? Reading, int? Processes);
    private readonly Dictionary<TabCpuTarget, Sample> samples = [];
    private sealed class HistoryBuffer
    {
        internal readonly Queue<TerminalResourceSample> Samples = new();
        internal IReadOnlyList<TerminalResourceSample>? Snapshot;
        internal (long Cpu, long Timestamp)? Counter;
    }

    private readonly Dictionary<TabCpuTarget, HistoryBuffer> histories = [];
    internal static readonly TimeSpan HistoryDuration = TimeSpan.FromMinutes(5);
    private const int MaximumHistorySamples = 301;

    internal IReadOnlyList<TerminalResourceSample> History(TabCpuTarget? target) =>
        target is { } key && histories.TryGetValue(key, out var history) ? history.Snapshot ??= Array.AsReadOnly(history.Samples.ToArray()) : [];

    private static void RecordHistory(HistoryBuffer buffer, TerminalResourceSample sample)
    {
        var history = buffer.Samples;
        while (history.TryPeek(out var oldest) && (history.Count >= MaximumHistorySamples ||
            Stopwatch.GetElapsedTime(oldest.Timestamp, sample.Timestamp) > HistoryDuration))
            history.Dequeue();
        history.Enqueue(sample);
        buffer.Snapshot = null;
    }

    internal void Retain(IEnumerable<TabCpuTarget> live)
    {
        var retained = live.ToHashSet();
        foreach (var target in histories.Keys.Where(key => !retained.Contains(key)).ToArray())
        {
            samples.Remove(target);
            histories.Remove(target);
        }
    }

    internal void Record(TabCpuTarget target, TerminalResourceSnapshot snapshot, long timestamp)
    {
        var local = snapshot.LocalCpuBasisPoints;
        var ancestor = snapshot.AncestorCpuBasisPoints;
        var total = snapshot.TotalCpuTime100ns;
        ulong? currentCommit = snapshot.CurrentJobCommitBytes is { State: ResourceReadingState.Known } memory
            ? memory.Value : null;
        int? applied = local is { State: ResourceReadingState.Known } configured ? configured.Value : null;
        if (!histories.TryGetValue(target, out var history))
            histories.Add(target, history = new());
        int? usageBasisPoints = null;
        if (history.Counter is { } priorSample &&
            total is { State: ResourceReadingState.Known, Value: { } totalCpu } && totalCpu >= priorSample.Cpu)
        {
            var elapsed = Stopwatch.GetElapsedTime(priorSample.Timestamp, timestamp);
            if (elapsed.TotalMilliseconds >= 250 && elapsed.TotalSeconds <= 10)
                usageBasisPoints = (int)Math.Round(Math.Clamp(
                    CpuUsage.BasisPoints(totalCpu - priorSample.Cpu, elapsed.Ticks, Environment.ProcessorCount), 0, 10_000));
        }
        history.Counter = total is { State: ResourceReadingState.Known, Value: >= 0 }
            ? (total.Value.Value, timestamp) : null;
        RecordHistory(history, new(timestamp, usageBasisPoints, currentCommit, applied,
            snapshot.PeakJobMemoryBytes is { State: ResourceReadingState.Known } peak ? peak.Value : null));
        if (local.State != ResourceReadingState.Known || local.Value is not > 0 ||
            total.State != ResourceReadingState.Known || total.Value is not >= 0)
        {
            samples.Remove(target);
            return;
        }
        // A shared ancestor also caps each individual process tree, but is not a
        // separate workspace cap. The aggregate describes the sampled terminal caps.
        var limit = ancestor is { State: ResourceReadingState.Known, Value: > 0 }
            ? Math.Min(local.Value.Value, ancestor.Value.Value) : local.Value.Value;
        var cpu = total.Value.Value;
        TabCpuReading? reading = null;
        if (samples.TryGetValue(target, out var previous) && previous.Limit == limit && previous.Cpu <= cpu)
        {
            var elapsed = Stopwatch.GetElapsedTime(previous.Timestamp, timestamp);
            if (elapsed.TotalMilliseconds >= 250 && elapsed.TotalSeconds <= 10)
            {
                var usage = CpuUsage.BasisPoints(cpu - previous.Cpu, elapsed.Ticks, Environment.ProcessorCount);
                if (previous.Reading is { } prior) usage = (usage + prior.Usage) / 2;
                reading = new(usage, limit);
            }
        }
        samples[target] = new(cpu, timestamp, limit, reading,
            snapshot.ActiveProcesses is { State: ResourceReadingState.Known } processes ? processes.Value : null);
    }

    internal (TabCpuReading? Cpu, int? Processes, long Timestamp) Latest(TabCpuTarget? key, long timestamp)
    {
        if (key is { } target && samples.TryGetValue(target, out var sample) &&
            Stopwatch.GetElapsedTime(sample.Timestamp, timestamp).TotalSeconds <= 10)
            return (sample.Reading, sample.Processes, sample.Timestamp);
        return default;
    }

    internal TabCpuReading? Aggregate(IEnumerable<TabCpuTarget?> targets, long timestamp)
    {
        double usage = 0;
        int limit = 0;
        foreach (var key in targets.Distinct())
        {
            if (key is not { } target || !samples.TryGetValue(target, out var sample) ||
                sample.Reading is not { } reading || Stopwatch.GetElapsedTime(sample.Timestamp, timestamp).TotalSeconds > 10)
                return null;
            usage += reading.Usage;
            limit += reading.Limit;
        }
        return limit > 0 ? new(usage, limit) : null;
    }
}
