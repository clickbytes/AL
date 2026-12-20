using System.Diagnostics;
using AL.Desktop;
using AL.Session.Contracts;

internal static class TabCpuChecks
{
    internal static void Run()
    {
        var target = new TabCpuTarget(Guid.NewGuid(), Guid.NewGuid(), 1);
        TabCpuTarget?[] terminals = [target, target];
        var sampler = new TabCpuSampler();
        var tick = Stopwatch.Frequency;
        var snapshot = TerminalResourceSnapshot.Unsupported with
        {
            ActiveProcesses = ResourceReading<int>.Known(3),
            LocalCpuBasisPoints = ResourceReading<int>.Known(500),
            AncestorCpuBasisPoints = ResourceReading<int>.Known(400),
            TotalCpuTime100ns = ResourceReading<long>.Known(0)
        };
        sampler.Record(target, snapshot, tick);
        if (sampler.Aggregate(terminals, tick) is not null)
            throw new InvalidOperationException("The first CPU sample should establish a baseline.");

        sampler.Record(target, snapshot with
        {
            TotalCpuTime100ns = ResourceReading<long>.Known(200_000L * Environment.ProcessorCount)
        }, 2 * tick);
        if (sampler.Latest(target, 2 * tick).Processes != 3 || sampler.Latest(target, 13 * tick) != default ||
            sampler.Latest(null, 2 * tick) != default)
            throw new InvalidOperationException("The inspector may only aggregate current, identified process counts.");
        var reading = sampler.Aggregate(terminals, 2 * tick);
        if (reading is not { Limit: 400 } data || Math.Abs(data.Fraction - .5) > .0001)
            throw new InvalidOperationException("CPU bars must use the effective cap and deduplicate terminals.");
        if (sampler.Aggregate([target, null], 2 * tick) is not null ||
            sampler.Aggregate(terminals, 13 * tick) is not null)
            throw new InvalidOperationException("Incomplete and stale usage should stay hidden.");
        var history = sampler.History(target);
        if (!ReferenceEquals(history, sampler.History(target)) || history.Count != 2 ||
            history[0].CpuBasisPoints is not null || history[1].CpuBasisPoints != 200)
            throw new InvalidOperationException("History should share the same immutable snapshot and report raw CPU deltas.");
        sampler.Record(target, snapshot with { CurrentJobCommitBytes = ResourceReading<ulong>.Known(16UL << 20) }, 3 * tick);
        sampler.Record(target, snapshot with { LocalCpuBasisPoints = ResourceReading<int>.Known(800) }, 4 * tick);
        var changed = sampler.History(target);
        if (changed[2] is not { CpuBasisPoints: null, CurrentCommitBytes: 16UL << 20 } ||
            changed[3] is not { CpuBasisPoints: 0, AppliedCpuBasisPoints: 800 } || history.Count != 2)
            throw new InvalidOperationException("History must preserve resets, measured zero, memory and new caps independently.");
        sampler.Record(target, snapshot, 305 * tick);
        if (sampler.History(target).Count != 1 || sampler.History(target)[0].CpuBasisPoints is not null)
            throw new InvalidOperationException("Only recent data remains, and gaps must not generate CPU values.");
        sampler.Retain([target with { StartedUtcTicks = target.StartedUtcTicks + 1 }]);
        if (sampler.History(target).Count != 0)
            throw new InvalidOperationException("History must not survive terminal identity replacement.");
    }
}
