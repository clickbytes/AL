using System.Diagnostics;
using AL.Desktop;
using AL.Session.Contracts;

internal static class TabCpuChecks
{
    internal static void Run()
    {
        TabCpuRoundChecks.Run();
        CheckBasisPoints();
        CheckHistoryTiming();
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
        if (sampler.Newest(target, 305 * tick) is not { Processes: 3 } || sampler.Newest(target, 320 * tick) is not null ||
            sampler.NewestSnapshot(target, 305 * tick)?.LocalCpuBasisPoints.Value != 500)
            throw new InvalidOperationException("The newest reading must carry processes and limits, and go stale.");
        CheckRows(sampler, target, 305 * tick);
        sampler.Retain([target with { StartedUtcTicks = target.StartedUtcTicks + 1 }]);
        if (sampler.History(target).Count != 0)
            throw new InvalidOperationException("History must not survive terminal identity replacement.");
    }

    private static void CheckRows(TabCpuSampler sampler, TabCpuTarget target, long timestamp)
    {
        var measured = new SessionInfo(target.Session, "pwsh", 1, target.StartedUtcTicks, 1, true, false);
        var unmeasured = measured with { Id = Guid.NewGuid() };
        var rows = TerminalUsageSource.Rows([unmeasured, measured, measured with { Id = Guid.NewGuid(), Exited = true }],
            target.Generation, sampler, timestamp, session => (session.Shell, "In background"));
        if (rows.Count != 2 || rows[0].Processes is not null || rows[1].Processes != 3 ||
            !TerminalUsageSource.Totals(rows).EndsWith("(2 of 2 not measured)", StringComparison.Ordinal))
            throw new InvalidOperationException("Rows list running terminals and say what was not measured.");
        var first = rows[0] with { CpuBasisPoints = 100 };
        var second = rows[1] with { CpuBasisPoints = 200 };
        Guid[] held = [first.Session, second.Session];
        if (!TerminalUsageTable.Order([first, second], [], true).SequenceEqual([second.Session, first.Session]) ||
            !TerminalUsageTable.Order([first, second], held, false).SequenceEqual(held))
            throw new InvalidOperationException("Rows sort by CPU and hold their order in between.");
    }

    private static void CheckBasisPoints()
    {
        if (CpuUsage.BasisPoints(0, 1, TimeSpan.FromMilliseconds(249), 1) is not null ||
            CpuUsage.BasisPoints(0, 1, TimeSpan.FromMilliseconds(250), 1) is not double min || min <= 0 ||
            CpuUsage.BasisPoints(0, 1, TimeSpan.FromSeconds(10), 1) is not double max || max <= 0 ||
            CpuUsage.BasisPoints(0, 1, TimeSpan.FromSeconds(10) + TimeSpan.FromTicks(1), 1) is not null ||
            CpuUsage.BasisPoints(2, 1, TimeSpan.FromSeconds(1), 1) is not null ||
            CpuUsage.BasisPoints(0, 1, TimeSpan.FromSeconds(1), 0) is not null)
            throw new InvalidOperationException("CPU usage rejects out-of-range intervals, decreasing counters, and zero processors.");
        var calculated = CpuUsage.BasisPoints(0, 50_000, TimeSpan.FromMilliseconds(250), 2);
        if (calculated is not double value || Math.Abs(value - 100) > 1e-9)
            throw new InvalidOperationException("CPU usage basis points must match the manually calculated value.");
    }

    private static void CheckHistoryTiming()
    {
        var target = new TabCpuTarget(Guid.NewGuid(), Guid.NewGuid(), 2);
        var basis = TerminalResourceSnapshot.Unsupported with
        {
            LocalCpuBasisPoints = ResourceReading<int>.Known(500),
            TotalCpuTime100ns = ResourceReading<long>.Known(100)
        };
        static int? SampleAt(TabCpuTarget target, TerminalResourceSnapshot basis, long elapsed, long cpuDelta)
        {
            var sampler = new TabCpuSampler();
            sampler.Record(target, basis, Stopwatch.Frequency);
            sampler.Record(target, basis with { TotalCpuTime100ns = ResourceReading<long>.Known(100 + cpuDelta) },
                Stopwatch.Frequency + elapsed);
            return sampler.History(target).Last().CpuBasisPoints;
        }
        long Ms(double value) => (long)(Stopwatch.Frequency * value / 1000);
        long Cpu(double milliseconds) => (long)(Stopwatch.Frequency * milliseconds / 1000);
        if (SampleAt(target, basis, Ms(249), Cpu(249)) is not null ||
            SampleAt(target, basis, Ms(250), Cpu(250)) is null ||
            SampleAt(target, basis, Ms(10_000), Cpu(10_000)) is null ||
            SampleAt(target, basis, Ms(10_000) + 1, Cpu(10_000)) is not null ||
            SampleAt(target, basis, Ms(500), -1) is not null)
            throw new InvalidOperationException("CPU history timing boundaries or decreasing counters changed.");
    }
}
