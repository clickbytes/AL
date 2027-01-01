using System.Diagnostics;

namespace AL.Desktop;

internal sealed class DevFlood(DevTerminals terminals, DevLifetime life, IDialogs dialogs, DevActivity begin)
{
    private CancellationTokenSource? running;
    private DevTerminal? recipient;

    internal bool Running => running is not null;

    internal async Task StartAsync(int lines)
    {
        var target = terminals.Focused();
        if (ChaosFlood.Unavailable(target.Shell, target.CanWrite, running is not null) is { } reason)
        {
            target.Notify(reason, true);
            return;
        }
        if (lines >= ChaosFlood.Large && !await dialogs.ConfirmAsync("Flood 1,000,000 lines",
            $"Print one million lines in {target.Label}. The terminal stays busy for minutes and the app may slow down. " +
            "Dev · Stop flood interrupts it, and it stops by itself after " +
            $"{ChaosFlood.Ceiling(lines).TotalMinutes:0} minutes.", "Flood", ConfirmationKind.Destructive)) return;
        // Consent applies only to the same writer, even if the pane attaches to another shell.
        if (life.Ending || !target.CanWrite) return;
        // Another flood may have started while the dialog was open.
        if (running is not null)
        {
            target.Notify("A flood is already running. Stop it first.", true);
            return;
        }
        var tag = Random.Shared.Next(100_000, 1_000_000);
        // Reserve the slot before the first await so a second invocation cannot slip in while typing.
        var cancel = running = CancellationTokenSource.CreateLinkedTokenSource(life.Token);
        recipient = target;
        var started = false;
        try
        {
            started = ChaosFlood.Build(target.Shell, lines, tag) is { } command && await target.TypeAsync(command);
            if (!started)
            {
                target.Notify("Could not type the flood command.", true);
                return;
            }
        }
        finally
        {
            if (!started) Release(cancel);
        }
        if (life.Ending || cancel.IsCancellationRequested)
        {
            Release(cancel);
            return;
        }
        target.Notify($"Flooding {lines:N0} lines. Dev · Stop flood interrupts.");
        _ = UiCommand.RunAsync(() => WatchAsync(target, lines, tag, cancel), "Dev flood watcher");
    }

    private async Task WatchAsync(DevTerminal target, int lines, int tag, CancellationTokenSource cancel)
    {
        using var activity = begin($"Flood · {target.Label} · Dev · Stop flood");
        var clock = Stopwatch.StartNew();
        var ceiling = ChaosFlood.Ceiling(lines);
        var marker = ChaosFlood.Marker(tag);
        try
        {
            while (!cancel.IsCancellationRequested && !life.Ending && target.CanWrite)
            {
                await Task.Delay(250, cancel.Token);
                if (!target.CanWrite) return;
                if (ChaosFlood.IsFinished(target.Controller.Frame, marker))
                {
                    var summary = ChaosFlood.Describe(lines, clock.Elapsed);
                    ChaosLog.Append(summary);
                    target.Notify(summary);
                    return;
                }
                if (clock.Elapsed > ceiling)
                {
                    await target.TypeAsync(ChaosFlood.Interrupt);
                    target.Notify($"Flood passed its {ceiling.TotalMinutes:0} minute ceiling and was interrupted.", true);
                    return;
                }
            }
        }
        catch (OperationCanceledException) { }
        finally { Release(cancel); }
    }

    private void Release(CancellationTokenSource cancel)
    {
        if (ReferenceEquals(running, cancel))
        {
            running = null;
            recipient = null;
        }
        cancel.Dispose();
    }

    internal async Task StopAsync()
    {
        if (running is not { } cancel || recipient is not { } target) return;
        if (!await target.TypeAsync(ChaosFlood.Interrupt))
        {
            // Keep the watcher alive: its ceiling still interrupts the flood later.
            target.Notify("Could not send Ctrl+C. The flood is still running.", true);
            return;
        }
        if (ReferenceEquals(running, cancel)) cancel.Cancel();
        target.Notify("Flood interrupted.");
    }
}
