using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace AL.PtyProbe;

internal sealed record CpuReading(long Elapsed100ns, long User100ns, long Kernel100ns,
    uint Active, long Counter, double? IntervalPercent);

internal sealed class CpuMeasurement
{
    public int Workers => CpuLoad.WorkerCount;
    public List<CpuReading> Samples { get; } = [];
    public double? MeanPercent { get; private set; }

    internal static long LastCounter(Capture output)
    {
        var match = Regex.Match(Encoding.ASCII.GetString(output.Snapshot()),
            @"AL-COUNT:(\d+):", RegexOptions.RightToLeft);
        return match.Success ? long.Parse(match.Groups[1].Value) : 0;
    }

    private static double Usage(CpuReading a, CpuReading b, uint processors)
    {
        long consumed = b.User100ns - a.User100ns + b.Kernel100ns - a.Kernel100ns;
        return 100.0 * consumed / (b.Elapsed100ns - a.Elapsed100ns) / processors;
    }

    internal void Measure(JobObject job, Capture output, uint processors, uint rate)
    {
        var clock = Stopwatch.StartNew();
        Thread.Sleep(2100);
        for (int i = 0; i <= 10; i++)
        {
            if (i > 0) Thread.Sleep(1010);
            var accounting = job.Accounting();
            var point = new CpuReading(clock.Elapsed.Ticks, accounting.User, accounting.Kernel,
                accounting.Active, LastCounter(output), null);
            if (i > 0)
                point = point with { IntervalPercent = Usage(Samples[^1], point, processors) };
            Samples.Add(point);
        }
        MeanPercent = Usage(Samples[0], Samples[^1], processors);
        if (Samples[0].Elapsed100ns < 2 * TimeSpan.TicksPerSecond ||
            Samples[^1].Elapsed100ns - Samples[0].Elapsed100ns < 10 * TimeSpan.TicksPerSecond ||
            Samples.Any(p => p.Active != 2 || p.Counter <= 0) ||
            Samples[^1].Counter <= Samples[0].Counter ||
            MeanPercent > rate / 100.0 + 2.0)
            throw new InvalidDataException("CPU duration, activity, progress or mean outside protocol");
    }
}
