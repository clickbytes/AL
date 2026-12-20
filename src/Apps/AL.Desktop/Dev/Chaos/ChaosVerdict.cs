using System.Diagnostics;

namespace AL.Desktop;

internal readonly record struct ChaosMetrics(int Handles, int Threads, long WorkingSetBytes, long ManagedBytes, int Panes)
{
    // Settles the process first (finalizers, full GC) so growth is not just garbage waiting for collection.
    internal static async Task<ChaosMetrics> CaptureAsync(int panes)
    {
        await Task.Delay(400);
        for (var i = 0; i < 2; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        using var process = Process.GetCurrentProcess();
        return new(process.HandleCount, process.Threads.Count, process.WorkingSet64, GC.GetTotalMemory(true), panes);
    }
}

internal sealed record ChaosThresholds(int Handles, int Threads, long ManagedBytes, long WorkingSetBytes)
{
    private const long Mb = 1024 * 1024;
    internal static ChaosThresholds Default { get; } = new(64, 8, 16 * Mb, 96 * Mb);
}

internal sealed record ChaosVerdict(bool Pass, string Summary, int Leaked = 0)
{
    // Compares process state before and after a churn run. Any count that is not back where it started
    // (panes, leaked sessions) fails regardless of the thresholds.
    internal static ChaosVerdict Evaluate(string name, int cycles, ChaosMetrics before, ChaosMetrics after,
        ChaosThresholds thresholds, int leaked = 0)
    {
        var failures = new List<string>();
        Check(failures, "handles", after.Handles - before.Handles, thresholds.Handles, "");
        Check(failures, "threads", after.Threads - before.Threads, thresholds.Threads, "");
        CheckBytes(failures, "heap", after.ManagedBytes - before.ManagedBytes, thresholds.ManagedBytes);
        CheckBytes(failures, "working set", after.WorkingSetBytes - before.WorkingSetBytes, thresholds.WorkingSetBytes);
        if (after.Panes != before.Panes) failures.Add($"panes {before.Panes}→{after.Panes}");
        if (leaked > 0) failures.Add($"{leaked} leaked session(s)");
        var numbers = $"handles {before.Handles}→{after.Handles} · threads {before.Threads}→{after.Threads} · " +
            $"heap {Mb(before.ManagedBytes)}→{Mb(after.ManagedBytes)} MB · ws {Mb(before.WorkingSetBytes)}→{Mb(after.WorkingSetBytes)} MB · " +
            $"panes {before.Panes}→{after.Panes}";
        return failures.Count == 0
            ? new(true, $"PASS · {name} · {cycles} cycles · {numbers}", leaked)
            : new(false, $"FAIL · {name} · {cycles} cycles · {string.Join(", ", failures)} · {numbers}", leaked);
    }

    // Self-test of the connection loss path: the app must reconnect to the same host and the shell must survive.
    internal static ChaosVerdict ForConnectionLoss(bool reconnected, bool sameHost, bool sessionSurvived,
        bool closedAfterwards, TimeSpan elapsed)
    {
        var failures = new List<string>();
        if (!reconnected) failures.Add("did not reconnect");
        else if (!sameHost) failures.Add("reconnected to a different host");
        if (!sessionSurvived) failures.Add("the test session was lost");
        if (!closedAfterwards) failures.Add("the test session was not closed");
        var seconds = elapsed.TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        return failures.Count == 0
            ? new(true, $"PASS · connection loss · reconnected in {seconds} s · session survived and was closed")
            : new(false, $"FAIL · connection loss · {string.Join(", ", failures)} · {seconds} s");
    }

    private static string Mb(long bytes) => (bytes / (1024.0 * 1024)).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);

    private static void Check(List<string> failures, string label, long growth, long limit, string unit)
    {
        if (growth > limit) failures.Add($"{label} +{growth}{unit} (limit +{limit})");
    }

    private static void CheckBytes(List<string> failures, string label, long growth, long limit)
    {
        if (growth > limit) failures.Add($"{label} +{Mb(growth)} MB (limit +{Mb(limit)} MB)");
    }
}
