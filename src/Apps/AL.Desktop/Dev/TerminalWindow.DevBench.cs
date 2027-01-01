namespace AL.Desktop;

// Dev commands for the terminal benchmark. Orchestration lives in Dev/Bench (BenchRunner, BenchReportDelivery);
// this partial only gathers terminals, asks the user and wires the pieces together.
internal sealed partial class TerminalWindow
{
    private CancellationTokenSource? benchRun;
    private BenchOptions benchLast = BenchOptions.Default;

    private IEnumerable<WorkspaceCommand> DevBenchCommands()
    {
        var running = benchRun is not null;
        var unavailable = running ? "A benchmark is already running"
            : DevScreenTerminals().Any(item => item.CanWrite) ? null : "No terminal with a writable session";
        yield return new("Dev · Benchmark…", "", BenchChooseAsync, "benchmark performance latency throughput",
            PaletteCategory.Dev, Id: "dev.bench.options", UnavailableReason: unavailable);
        yield return new("Dev · Benchmark this terminal (quick)", "",
            () => BenchStartAsync(new BenchOptions(BenchScope.ThisTerminal, BenchProfile.Quick, BenchReportPlacement.EachTerminal)),
            "benchmark performance quick", PaletteCategory.Dev, Id: "dev.bench.quick", UnavailableReason: unavailable);
        yield return new("Dev · Stop benchmark", "", () => { benchRun?.Cancel(); return Task.CompletedTask; },
            "benchmark cancel abort", PaletteCategory.Dev, Id: "dev.bench.stop",
            UnavailableReason: running ? null : "No benchmark is running");
    }

    private async Task BenchChooseAsync()
    {
        if (benchRun is not null) return;
        if (await BenchOptionsDialog.ShowAsync(this, DialogTheme, benchLast) is not { } options) return;
        benchLast = options;
        await BenchStartAsync(options);
    }

    private async Task BenchStartAsync(BenchOptions options)
    {
        if (benchRun is not null || closing) return;
        if (options.NeedsConfirmation && !await ConfirmAsync("Run benchmark",
                "The benchmark types commands into " + (options.Scope == BenchScope.ScreenParallel
                    ? "all terminals of this screen at the same time and competes for CPU and limits. "
                    : "the selected terminals and runs for about a minute each. ") +
                "Do not type in them until it finishes; Dev · Stop benchmark cancels the run.",
                "Start", ConfirmationKind.Destructive)) return;
        if (benchRun is not null || closing) return;

        IReadOnlyList<DevTerminal> chosen = options.Scope == BenchScope.ThisTerminal ? new[] { DevFocusedTerminal() } : DevScreenTerminals();
        var screen = chosen
            .Select(item => (IBenchTarget)new BenchRunTarget(item)).ToArray();
        if (screen.Length == 0) return;
        var runId = Guid.NewGuid();
        using var cancellation = new CancellationTokenSource();
        benchRun = cancellation;
        var anchor = screen.FirstOrDefault(item => item.IsFocused) ?? screen[0];
        try
        {
            anchor.Notify($"Benchmark started · {options.Profile}");
            var target = screen.Length == 1 ? anchor.Label : $"{screen.Length} terminals";
            using var activity = statusBar.Activity.Begin($"Benchmark · {target} · Dev · Stop benchmark", animate: false);
            var outcomes = await BenchRunner.RunDetailedAsync(screen, options.Scope, options.Profile, null,
                cancellation.Token, runId);
            if (closing) return;
            if (outcomes.Count == 0) { anchor.Notify("Benchmark stopped"); return; }
            activity.Message = $"Writing benchmark report · {target}";
            await BenchReportDelivery.DeliverAsync(outcomes, screen, options.Placement, runId, new BenchStoreBackend());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            anchor.Notify($"Benchmark report failed: {e.Message}", true);
        }
        finally
        {
            benchRun = null;
        }
    }
}
