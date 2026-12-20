using System.Diagnostics;

namespace AL.Desktop;

// Measures one terminal. The app side (what is drawn, UI delay, resources) is observed directly; the shell side
// runs built-in commands (Get-Content / type, echo). Phases run in a fixed order and each publishes into the result.
internal static class BenchEngine
{
    private static readonly TimeSpan IdleSample = TimeSpan.FromSeconds(5);

    // Runs the suite on one terminal for the profile's duration and returns every metric. Never throws for an
    // unsupported terminal: it returns a result whose Skipped explains why. Honors cancellation by returning what it has.
    internal static async Task<BenchResult> RunAsync(DevTerminal terminal, BenchProfile profile, Guid runId,
        IProgress<string>? progress, CancellationToken cancellation)
    {
        var started = DateTimeOffset.Now;
        var clock = Stopwatch.StartNew();
        var shell = terminal.Session?.Shell ?? "";
        BenchResult Make(IReadOnlyList<BenchMetric> metrics, string? skipped = null) =>
            new(runId, terminal.Label, shell, profile, started, clock.Elapsed, metrics, skipped);

        if (terminal.Session is null || terminal.Controller.Frame is null)
            return Make([], "No attached terminal session.");

        var metrics = new List<BenchMetric>();
        using var screen = new ScreenWatcher(terminal);
        var context = new BenchContext(terminal, profile, runId, progress, screen);
        var processes = new AppProcessSampler();
        var heartbeat = new UiHeartbeat();
        var before = processes.Take(true);
        var windowStart = Stopwatch.GetTimestamp();
        processes.Start();
        try
        {
            await RunPhasesAsync(context, metrics, heartbeat, cancellation);
            await FillSoakAsync(context, cancellation);
        }
        catch (OperationCanceledException) { metrics.Add(BenchMetrics.NotAvailable("Run", "Cancelled", "stopped before the end; the metrics above are partial")); }
        catch (Exception failure)
        {
            metrics.Add(BenchMetrics.NotAvailable("Run", "Failure", $"{failure.GetType().Name}: {failure.Message}"));
        }
        finally
        {
            var samples = await processes.StopAsync();
            var windowEnd = Stopwatch.GetTimestamp();
            await heartbeat.StopAsync();
            var after = processes.Take(true);
            metrics.AddRange(BenchResources.Summarize(terminal.History, windowStart, windowEnd, before, after, samples,
                profile == BenchProfile.Soak));
        }
        return Make(metrics);
    }

    private static async Task RunPhasesAsync(BenchContext context, List<BenchMetric> metrics, UiHeartbeat heartbeat,
        CancellationToken cancellation)
    {
        if (!Supported(context, out var reason))
        {
            metrics.Add(BenchMetrics.NotAvailable("Shell", "Shell-side metrics", reason));
            await IdleHeartbeatAsync(context, metrics, heartbeat, cancellation);
            return;
        }
        if (!await CommandLatencyPhase.RunAsync(context, metrics, cancellation))
        {
            metrics.Add(BenchMetrics.NotAvailable("Shell", "Shell-side metrics",
                "the shell did not answer a command within 5 s (busy or not at a prompt)"));
            await IdleHeartbeatAsync(context, metrics, heartbeat, cancellation);
            return;
        }
        await TypingLatencyPhase.RunAsync(context, metrics, cancellation);

        if (UiHeartbeat.Available) heartbeat.Start();
        try { await OutputThroughputPhase.RunAsync(context, metrics, cancellation); }
        finally { metrics.AddRange(UiHeartbeat.Metrics(await heartbeat.StopAsync(), "UI", "UI delay (output)")); }

        await BufferPhase.RunAsync(context, metrics, cancellation);
        await ResizePhase.RunAsync(context, metrics, cancellation);
    }

    private static bool Supported(BenchContext context, out string reason)
    {
        reason = "";
        var terminal = context.Terminal;
        if (terminal.IsRemote) reason = "a remote (SSH) terminal cannot read the local test files";
        else if (!BenchShellCommands.Supports(context.Shell)) reason = "only PowerShell and cmd are supported";
        else if (!terminal.CanWrite) reason = "input control belongs to another client";
        else if (terminal.Controller.Frame is { Alternate: true }) reason = "an application owns the screen";
        return reason.Length == 0;
    }

    // App-side only: sample the UI thread while nothing runs in the shell.
    private static async Task IdleHeartbeatAsync(BenchContext context, List<BenchMetric> metrics, UiHeartbeat heartbeat,
        CancellationToken cancellation)
    {
        if (!UiHeartbeat.Available)
        {
            metrics.Add(BenchMetrics.NotAvailable("UI", "UI delay (idle)", "no UI thread in this process"));
            return;
        }
        context.Report("Sampling the UI thread");
        heartbeat.Start();
        try { await Task.Delay(Min(IdleSample, context.Duration), cancellation); }
        finally { metrics.AddRange(UiHeartbeat.Metrics(await heartbeat.StopAsync(), "UI", "UI delay (idle)")); }
    }

    // Soak keeps observing until its duration is used, so the memory trend covers the whole minute.
    private static async Task FillSoakAsync(BenchContext context, CancellationToken cancellation)
    {
        if (context.Profile != BenchProfile.Soak) return;
        while (context.Clock.Elapsed < context.Duration)
        {
            context.Report($"Soak {context.Clock.Elapsed.TotalSeconds:0}/{context.Duration.TotalSeconds:0} s");
            await Task.Delay(Min(TimeSpan.FromSeconds(1), context.Duration - context.Clock.Elapsed), cancellation);
        }
    }

    private static TimeSpan Min(TimeSpan left, TimeSpan right) => left < right ? left : right;
}
