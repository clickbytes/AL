using System.Diagnostics;
using AL.Session.Contracts;

namespace AL.Desktop;

internal readonly record struct TabCpuTarget(Guid Generation, Guid Session, long StartedUtcTicks);

internal readonly record struct TabCpuReading(double Usage, int Limit)
{
    internal double Fraction => Math.Clamp(Usage / Limit, 0, 1);
}

internal sealed class TabCpuSampler
{
    private sealed record Sample(long Cpu, long Timestamp, int Limit, TabCpuReading? Reading, int? Processes);
    private readonly Dictionary<TabCpuTarget, Sample> samples = [];

    internal void Retain(IEnumerable<TabCpuTarget> live)
    {
        var retained = live.ToHashSet();
        foreach (var target in samples.Keys.Where(key => !retained.Contains(key)).ToArray())
            samples.Remove(target);
    }

    internal void Record(TabCpuTarget target, TerminalResourceSnapshot snapshot, long timestamp)
    {
        var local = snapshot.LocalCpuBasisPoints;
        var ancestor = snapshot.AncestorCpuBasisPoints;
        var total = snapshot.TotalCpuTime100ns;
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
                var usage = (cpu - previous.Cpu) / (double)elapsed.Ticks * 10_000 / Environment.ProcessorCount;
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
