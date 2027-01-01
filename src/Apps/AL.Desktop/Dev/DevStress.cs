using System.Diagnostics;
using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed class DevStress(DevTerminals terminals, DevLifetime life, IDialogs dialogs, DevActivity begin)
{
    private readonly Dictionary<Guid, (StressSpec Spec, CancellationTokenSource Cancel)> stressRuns = [];

    internal IEnumerable<WorkspaceCommand> Commands()
    {
        var target = terminals.Focused();
        var running = stressRuns.TryGetValue(target.Id, out var run);
        var reason = StressAvailability.Reason(target.Shell, target.Session is { } session ? WorkspaceStyle.ProfileLabel(session.Shell) : null,
            target.CanWrite, running, Environment.ProcessPath);
        foreach (var preset in StressPresets.All)
            yield return new(preset.Title, "", () => StartStress(target, preset), "stress load test resources counters",
                PaletteCategory.Dev, Id: preset.Id, UnavailableReason: reason);
        yield return new("Dev · Stop stress", "", () => StopStress(target), "stress stop cancel",
            PaletteCategory.Dev, Id: "dev.stress.stop",
            UnavailableReason: running ? null : "No stress test is running in this terminal.");
    }

    private Task StartStress(DevTerminal target, StressPreset preset)
    {
        _ = RunStressAsync(target, preset);
        return Task.CompletedTask;
    }

    private Task StopStress(DevTerminal target)
    {
        if (stressRuns.TryGetValue(target.Id, out var run))
        {
            try { StressPaths.RequestStop(run.Spec); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                target.Notify($"Stress stop marker failed: {exception.Message}", true);
            }
            run.Cancel.Cancel();
        }
        return Task.CompletedTask;
    }

    private async Task RunStressAsync(DevTerminal target, StressPreset preset)
    {
        StressSpec? spec = null;
        CancellationTokenSource? cancel = null;
        try
        {
            if (life.Ending) return;
            if (preset.Confirmation is { } warning &&
                !await dialogs.ConfirmAsync("Stress test", warning, "Run", ConfirmationKind.Neutral)) return;
            // The dialog was open for a while: the terminal may have changed under it.
            if (life.Ending) return;
            var exe = Environment.ProcessPath;
            if (StressAvailability.Reason(target.Shell, null, target.CanWrite, stressRuns.ContainsKey(target.Id), exe) is { } blocked)
            {
                target.Notify($"Stress {preset.Label} not started: {blocked}", true);
                return;
            }
            spec = preset.Create(Guid.NewGuid().ToString("N"),
                Environment.GetEnvironmentVariable(DevMode.DirectoryVariable) is { Length: > 0 }
                    ? Path.Combine(DevMode.Directory, "stress") : null);
            var line = StressCommandLine.Build(target.Shell, exe!, spec);
            if (line is null)
            {
                target.Notify($"Stress {preset.Label} not started: the application path cannot be quoted for this shell.", true);
                return;
            }
            cancel = new CancellationTokenSource();
            stressRuns[target.Id] = (spec, cancel);
            using var stopping = life.Token.Register(() => StopStress(target));
            using var activity = begin($"Preparing stress test · {target.Label}");
            TerminalResourceSnapshot? baseline = null;
            try { baseline = await target.ReadSnapshotAsync(cancel.Token); }
            catch (Exception exception) when (exception is not OperationCanceledException) { }
            var start = Stopwatch.GetTimestamp();
            cancel.Token.ThrowIfCancellationRequested();
            if (life.Ending || !await target.TypeAsync(line))
            {
                target.Notify($"Stress {preset.Label} not started: the terminal refused the input.", true);
                return;
            }
            target.Notify($"Stress {preset.Label} running in {target.Label}");
            activity.Message = $"Stress · {target.Label} · Dev · Stop stress";
            var observation = await StressMonitor.CollectAsync(spec, start, () => target.History,
                target.ReadSnapshotAsync, baseline, StressVerdict.MonitorDuration(spec), TimeSpan.FromSeconds(1), cancel.Token);
            var outcome = StressVerdict.Evaluate(observation);
            target.Notify($"Stress {preset.Label}: {(outcome.Passed ? "PASS" : "FAIL")} ({outcome.Summary})", !outcome.Passed);
        }
        catch (OperationCanceledException)
        {
            target.Notify($"Stress {preset.Label} stopped");
            // Give the helper time to see the marker before it is removed.
            await Task.Delay(3000);
        }
        catch (Exception exception)
        {
            target.Notify($"Stress {preset.Label} failed: {exception.Message}", true);
        }
        finally
        {
            if (spec is not null)
            {
                StressPaths.ClearStop(spec);
                stressRuns.Remove(target.Id);
                cancel?.Dispose();
            }
        }
    }
}
