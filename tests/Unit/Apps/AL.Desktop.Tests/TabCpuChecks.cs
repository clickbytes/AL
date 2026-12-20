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
        var reading = sampler.Aggregate(terminals, 2 * tick);
        if (reading is not { Limit: 400 } data || Math.Abs(data.Fraction - .5) > .0001)
            throw new InvalidOperationException("CPU bars must use the effective cap and deduplicate terminals.");
        if (sampler.Aggregate([target, null], 2 * tick) is not null ||
            sampler.Aggregate(terminals, 13 * tick) is not null)
            throw new InvalidOperationException("Incomplete and stale usage should stay hidden.");
    }
}
