using System.Globalization;

namespace AL.Desktop;

// Pure judgement of a stress run from the readings the terminal's footer already collects.
//
// Timeline (seconds after the command was typed, S = spec.Seconds, A = StartupAllowance):
//   load runs somewhere in [0..A, S..S+A]  (the shell needs a moment to start the helper)
//   steady window  = [A + min(S/3, 5), S]   ignored before: start-up and ramp; after S the load may already be gone
//   release window = [S + 1, S + A + 5]     samples fully after the load; the stop must show within 5 s
// Rules (all readings are 1/100 %, bytes or counts):
//   CPU, no limit below target : mean(steady) within target +-35% +-1 pp.
//   CPU, limit L < target      : mean(steady) <= L + 100 bp ("limit not enforced" otherwise) and >= 35% of L.
//   CPU, both                  : the lowest release reading is < max(2 pp, 10% of target).
//   Memory                     : commit grows >= 80% of the request over the baseline, job peak reaches baseline +
//                                80%; some release reading is <= baseline + 20% of the request.
//   Memory, limit M below the request : commit stays <= M + 5% + 8 MiB and reaches >= 50% of M - baseline.
//   Processes                  : active count reaches baseline + 90% of the request and returns to <= baseline + 1.
//   Processes, limit P below the request : count stays <= P and reaches >= 90% of P.
internal static class StressVerdict
{
    internal const double StartupAllowance = 2;
    private const double ReleaseTail = 5;

    internal static StressOutcome Evaluate(StressObservation observation) => observation.Spec.Kind switch
    {
        StressKind.Cpu => Cpu(observation),
        StressKind.Memory => Memory(observation),
        StressKind.Processes => Processes(observation),
        _ => throw new ArgumentException("Only Cpu, Memory and Processes runs have a verdict.")
    };

    // How long a monitor keeps sampling: the run, the start-up allowance and the release tail plus one sample.
    internal static TimeSpan MonitorDuration(StressSpec spec) =>
        TimeSpan.FromSeconds(spec.Seconds + StartupAllowance + ReleaseTail + 1);

    private static StressOutcome Cpu(StressObservation run)
    {
        var spec = run.Spec;
        double target = spec.Percent * 100;
        var from = StartupAllowance + Math.Min(spec.Seconds / 3.0, 5);
        var steady = run.Samples.Where(s => s.CpuBasisPoints is not null && run.Seconds(s.Timestamp) >= from &&
            run.Seconds(s.Timestamp) <= spec.Seconds).ToArray();
        if (steady.Length == 0) return Fail($"no CPU readings between {Format(from)} s and {spec.Seconds} s");
        var mean = steady.Average(s => (double)s.CpuBasisPoints!.Value);
        var limit = steady.Where(s => s.AppliedCpuBasisPoints is > 0).Select(s => s.AppliedCpuBasisPoints).LastOrDefault();
        var detail = $"mean {Pct(mean)} of {steady.Length} readings";
        string verdict;
        if (limit is { } cap && cap < target)
        {
            if (mean > cap + 100) return Fail($"limit not enforced: {detail} above limit {Pct(cap)} + 1.00 pp");
            if (mean < cap * 0.35) return Fail($"load not reaching the limit: {detail}, limit {Pct(cap)}");
            verdict = $"limit {Pct(cap)} enforced, {detail}";
        }
        else
        {
            var tolerance = target * 0.35 + 100;
            if (Math.Abs(mean - target) > tolerance)
                return Fail($"{detail}, target {Pct(target)} +-{Pct(tolerance)}");
            verdict = $"{detail}, target {Pct(target)}";
        }
        var floor = Math.Max(200, target * 0.10);
        var release = Lowest(run, s => (double?)s.CpuBasisPoints);
        if (release is not { } lowest) return Fail($"{verdict}; no CPU reading after the stop");
        return lowest < floor ? Pass($"{verdict}; {Pct(lowest)} after stop")
            : Fail($"{verdict}; still {Pct(lowest)} within 5 s of the stop (needs < {Pct(floor)})");
    }

    private static StressOutcome Memory(StressObservation run)
    {
        var spec = run.Spec;
        var request = (double)spec.Bytes;
        var before = run.Samples.LastOrDefault(s => run.Seconds(s.Timestamp) <= 0 && s.CurrentCommitBytes is not null);
        if (before.CurrentCommitBytes is not { } baseline) return Fail("no commit reading from before the run");
        var during = run.Samples.Where(s => run.Seconds(s.Timestamp) > 0 && s.CurrentCommitBytes is not null &&
            run.Seconds(s.Timestamp) <= spec.Seconds + StartupAllowance).ToArray();
        if (during.Length == 0) return Fail("no commit readings during the run");
        var top = (double)during.Max(s => s.CurrentCommitBytes!.Value);
        var growth = top - baseline;
        var release = Lowest(run, s => (double?)s.CurrentCommitBytes);
        string verdict;
        if (run.Limits.MemoryBytes is { } limit && limit < baseline + request)
        {
            if (top > limit * 1.05 + (8 << 20)) return Fail($"limit not enforced: commit {Mib(top)} above limit {Mib(limit)}");
            var room = limit - (double)baseline;
            if (room > 0 && growth < room * 0.5) return Fail($"load stopped short of the limit: +{Mib(growth)} of {Mib(room)} room");
            verdict = $"limit {Mib(limit)} enforced, commit +{Mib(growth)}";
        }
        else
        {
            if (growth < request * 0.8) return Fail($"commit grew +{Mib(growth)} of {Mib(request)} requested (needs 80%)");
            var peaks = during.Where(s => s.PeakJobMemoryBytes is not null).ToArray();
            if (peaks.Length > 0 && peaks.Max(s => s.PeakJobMemoryBytes!.Value) < baseline + request * 0.8)
                return Fail($"job peak {Mib(peaks.Max(s => s.PeakJobMemoryBytes!.Value))} below baseline {Mib(baseline)} + 80% of {Mib(request)}");
            verdict = $"commit +{Mib(growth)} of {Mib(request)}";
        }
        var ceiling = baseline + request * 0.2;
        if (release is not { } lowest) return Fail($"{verdict}; no commit reading after release");
        return lowest <= ceiling ? Pass($"{verdict}; back to +{Mib(Math.Max(0, lowest - baseline))} after release")
            : Fail($"{verdict}; commit still +{Mib(lowest - baseline)} within 5 s of release (needs <= +{Mib(request * 0.2)})");
    }

    private static StressOutcome Processes(StressObservation run)
    {
        var spec = run.Spec;
        var earlier = run.Processes.Where(p => run.Seconds(p.Timestamp) <= 0).ToArray();
        if (earlier.Length == 0) return Fail("no process count from before the run");
        var baseline = earlier[^1].Count;
        var during = run.Processes.Where(p => run.Seconds(p.Timestamp) > 0 && run.Seconds(p.Timestamp) <= spec.Seconds + StartupAllowance).ToArray();
        if (during.Length == 0) return Fail("no process counts during the run");
        var top = during.Max(p => p.Count);
        string verdict;
        if (run.Limits.Processes is { } limit && limit < baseline + spec.Count + 1)
        {
            if (top > limit) return Fail($"limit not enforced: {top} active processes above limit {limit}");
            if (top < Math.Ceiling(limit * 0.9)) return Fail($"load stopped short of the limit: {top} of {limit} active");
            verdict = $"limit {limit} enforced, peak {top} active";
        }
        else
        {
            var need = baseline + (int)Math.Ceiling(spec.Count * 0.9);
            if (top < need) return Fail($"peak {top} active processes, needs {need} (baseline {baseline} + 90% of {spec.Count})");
            verdict = $"peak {top} active, baseline {baseline}, requested {spec.Count}";
        }
        var release = LowestProcesses(run);
        if (release is not { } lowest) return Fail($"{verdict}; no process count after the run");
        return lowest <= baseline + 1 ? Pass($"{verdict}; back to {lowest}")
            : Fail($"{verdict}; still {lowest} active within 5 s of the end (baseline {baseline})");
    }

    // Lowest reading taken fully after the load ended, or null when there is none.
    private static double? Lowest(StressObservation run, Func<TerminalResourceSample, double?> read)
    {
        double? lowest = null;
        foreach (var sample in run.Samples)
            if (InRelease(run, sample.Timestamp) && read(sample) is { } value && (lowest is null || value < lowest)) lowest = value;
        return lowest;
    }

    private static int? LowestProcesses(StressObservation run)
    {
        int? lowest = null;
        foreach (var reading in run.Processes)
            if (InRelease(run, reading.Timestamp) && (lowest is null || reading.Count < lowest)) lowest = reading.Count;
        return lowest;
    }

    private static bool InRelease(StressObservation run, long timestamp)
    {
        var seconds = run.Seconds(timestamp);
        return seconds >= run.Spec.Seconds + 1 && seconds <= run.Spec.Seconds + StartupAllowance + ReleaseTail;
    }

    private static string Pct(double basisPoints) => (basisPoints / 100).ToString("0.0", CultureInfo.InvariantCulture) + "%";
    private static string Mib(double bytes) => (bytes / (1 << 20)).ToString("0", CultureInfo.InvariantCulture) + " MiB";
    private static string Format(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);
    private static StressOutcome Pass(string text) => new(true, text);
    private static StressOutcome Fail(string text) => new(false, text);
}
