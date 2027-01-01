using System.Diagnostics;
using AL.Session.Contracts;

namespace AL.Desktop;

internal readonly record struct TabCpuTarget(Guid Generation, Guid Session, long StartedUtcTicks);

internal readonly record struct TabCpuReading(double Usage, int Limit)
{
    internal double Fraction => Math.Clamp(Usage / Limit, 0, 1);
}

internal readonly record struct TerminalResourceSample(long Timestamp, int? CpuBasisPoints,
    ulong? CurrentCommitBytes, int? AppliedCpuBasisPoints, ulong? PeakJobMemoryBytes = null, int? Processes = null);

internal sealed class TabCpuSampler
{
    // A terminal without a limit of its own is measured against the whole processor.
    private const int WholeProcessor = 10_000;

    private sealed record Sample(long Cpu, long Timestamp, int Limit, TabCpuReading? Reading, int? Processes);
    private readonly Dictionary<TabCpuTarget, Sample> samples = [];
    private sealed class HistoryBuffer
    {
        internal readonly Queue<TerminalResourceSample> Samples = new();
        internal IReadOnlyList<TerminalResourceSample>? Snapshot;
        internal (long Cpu, long Timestamp)? Counter;
        internal (TerminalResourceSnapshot Snapshot, long Timestamp)? Latest;
    }

    private readonly Dictionary<TabCpuTarget, HistoryBuffer> histories = [];
    internal static readonly TimeSpan HistoryDuration = TimeSpan.FromMinutes(5);
    private const int MaximumHistorySamples = 301;

    internal IReadOnlyList<TerminalResourceSample> History(TabCpuTarget? target) =>
        target is { } key && histories.TryGetValue(key, out var history) ? history.Snapshot ??= Array.AsReadOnly(history.Samples.ToArray()) : [];

    /// <summary>The newest reading of a terminal. Null when there is none or it is stale.</summary>
    internal TerminalResourceSample? Newest(TabCpuTarget? target, long timestamp) =>
        History(target) is { Count: > 0 } history &&
        ResourceFreshness.IsAggregateCurrent(history[^1].Timestamp, timestamp) ? history[^1] : null;

    /// <summary>What the host last said about a terminal, with its limits. Null when stale.</summary>
    internal TerminalResourceSnapshot? NewestSnapshot(TabCpuTarget? target, long timestamp) =>
        target is { } key && histories.TryGetValue(key, out var history) && history.Latest is { } latest &&
        ResourceFreshness.IsAggregateCurrent(latest.Timestamp, timestamp) ? latest.Snapshot : null;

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
            total is { State: ResourceReadingState.Known, Value: { } totalCpu })
        {
            var elapsed = Stopwatch.GetElapsedTime(priorSample.Timestamp, timestamp);
            if (CpuUsage.BasisPoints(priorSample.Cpu, totalCpu, elapsed, Environment.ProcessorCount) is { } usage)
                usageBasisPoints = (int)Math.Round(Math.Clamp(usage, 0, 10_000));
        }
        history.Counter = total is { State: ResourceReadingState.Known, Value: >= 0 }
            ? (total.Value.Value, timestamp) : null;
        history.Latest = (snapshot, timestamp);
        RecordHistory(history, new(timestamp, usageBasisPoints, currentCommit, applied,
            snapshot.PeakJobMemoryBytes is { State: ResourceReadingState.Known } peak ? peak.Value : null,
            snapshot.ActiveProcesses is { State: ResourceReadingState.Known } active ? active.Value : null));
        int? own = local.State == ResourceReadingState.Unconfigured ? WholeProcessor
            : local is { State: ResourceReadingState.Known, Value: > 0 } ? local.Value : null;
        if (own is not { } cap || total.State != ResourceReadingState.Known || total.Value is not >= 0)
        {
            samples.Remove(target);
            return;
        }
        // A shared ancestor also caps each individual process tree, but is not a
        // separate workspace cap. The aggregate describes the sampled terminal caps.
        var limit = ancestor is { State: ResourceReadingState.Known, Value: > 0 }
            ? Math.Min(cap, ancestor.Value.Value) : cap;
        var cpu = total.Value.Value;
        TabCpuReading? reading = null;
        if (samples.TryGetValue(target, out var previous) && previous.Limit == limit)
        {
            var elapsed = Stopwatch.GetElapsedTime(previous.Timestamp, timestamp);
            if (CpuUsage.BasisPoints(previous.Cpu, cpu, elapsed, Environment.ProcessorCount) is { } usage)
            {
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
            ResourceFreshness.IsAggregateCurrent(sample.Timestamp, timestamp))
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
                sample.Reading is not { } reading || !ResourceFreshness.IsAggregateCurrent(sample.Timestamp, timestamp))
                return null;
            usage += reading.Usage;
            limit += reading.Limit;
        }
        // Terminals without a limit share the same processor, so together they cannot have more than all of it.
        return limit > 0 ? new(usage, Math.Min(limit, WholeProcessor)) : null;
    }
}
