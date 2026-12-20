namespace AL.Desktop;

// Runs a churn test: measure, repeat one cycle up to a hard ceiling, measure again, judge.
internal static class ChaosChurn
{
    internal const int PaneCycles = 50;
    internal const int SessionCycles = 20;

    internal static int Clamp(int requested, int ceiling) => Math.Clamp(requested, 1, ceiling);

    // `cycle` returns null on success or the reason the run must stop. `leaked` is read after the final capture.
    internal static async Task<ChaosVerdict> RunAsync(string name, int requested, int ceiling,
        Func<int> panes, Func<int, CancellationToken, Task<string?>> cycle, Func<Task<int>> leaked,
        Action<string> progress, CancellationToken cancellation, ChaosThresholds? thresholds = null)
    {
        var cycles = Clamp(requested, ceiling);
        var before = await ChaosMetrics.CaptureAsync(panes());
        var done = 0;
        string? stopped = null;
        for (; done < cycles && stopped is null && !cancellation.IsCancellationRequested; done++)
        {
            stopped = await cycle(done + 1, cancellation);
            if (done % 5 == 4) progress($"{name} {done + 1}/{cycles}");
        }
        if (stopped is null && cancellation.IsCancellationRequested) stopped = "cancelled";
        var after = await ChaosMetrics.CaptureAsync(panes());
        var verdict = ChaosVerdict.Evaluate(name, done, before, after, thresholds ?? ChaosThresholds.Default, await leaked());
        return stopped is null ? verdict : verdict with { Pass = false, Summary = $"FAIL · stopped: {stopped} · {verdict.Summary}" };
    }
}
