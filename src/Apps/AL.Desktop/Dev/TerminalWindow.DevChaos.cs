using System.Diagnostics;
using Avalonia.Threading;

namespace AL.Desktop;

// Dev commands for output flood, churn and fault injection. Logic lives in Dev/Chaos; this part only reaches window state.
internal sealed partial class TerminalWindow
{
    private static readonly TimeSpan chaosCpuOutage = TimeSpan.FromSeconds(15);
    private readonly ChaosHud chaosHud = new();
    private readonly CancellationTokenSource chaosLifetime = new();
    private bool chaosHudShown;
    private bool chaosRunning;
    private bool chaosHooked;
    private CancellationTokenSource? chaosFlood;
    private DevTerminal? chaosFloodTarget;

    private IEnumerable<WorkspaceCommand> DevChaosCommands()
    {
        var focused = DevFocusedTerminal();
        var flood = ChaosFlood.Unavailable(focused.Shell, focused.CanWrite, chaosFlood is not null);
        yield return ChaosCommand("Dev · Flood output · 100k lines", "flood", "stress output lines",
            () => ChaosFloodAsync(ChaosFlood.Small), flood);
        yield return ChaosCommand("Dev · Flood output · 1M lines", "flood.million", "stress output lines million",
            () => ChaosFloodAsync(ChaosFlood.Large), flood);
        yield return ChaosCommand("Dev · Stop flood", "flood.stop", "interrupt ctrl c",
            ChaosStopFloodAsync, chaosFlood is null ? "No flood is running." : null);

        var busy = ChaosBusyReason();
        yield return ChaosCommand("Dev · Churn panes · 50 cycles", "churn.panes", "split close leak handles",
            () => ChaosRun(ChaosChurnPanesAsync), busy ?? ChaosPaneChurnReason());
        yield return ChaosCommand("Dev · Churn sessions · 20 cycles", "churn.sessions", "terminals create close orphans leak",
            () => ChaosRun(ChaosChurnSessionsAsync), busy ?? ChaosSessionChurnReason());

        yield return ChaosCommand("Dev · Simulate host connection lost · test session", "fault.loss.test",
            "disconnect reconnect fault", () => ChaosRun(ChaosLossSelfTestAsync), busy ?? ChaosSessionChurnReason());
        yield return ChaosCommand("Dev · Simulate host connection lost · focused terminal", "fault.loss.focused",
            "disconnect reconnect fault", ChaosLossFocusedAsync, controller.Connected ? null : "The session host is not connected.");
        yield return ChaosCommand("Dev · Simulate unavailable CPU reading (15 s)", "fault.cpu",
            "resource sampler null gap fault", ChaosCpuOutageAsync, null);
        yield return ChaosCommand(chaosHudShown ? "Dev · Frame HUD (on)" : "Dev · Frame HUD", "hud",
            "fps frame time hitch overlay", ChaosToggleHud, null);
    }

    private static WorkspaceCommand ChaosCommand(string title, string name, string aliases, Func<Task> run, string? unavailable) =>
        new(title, "", run, aliases, PaletteCategory.Dev, Id: $"dev.chaos.{name}", UnavailableReason: unavailable);

    // Long runs go to the background so the palette is free at once.
    private Task ChaosRun(Func<Task> run)
    {
        _ = UiCommand.RunAsync(run, "Dev chaos test");
        return Task.CompletedTask;
    }

    private string? ChaosBusyReason() => chaosRunning ? "A chaos test is already running." : null;

    private string? ChaosPaneChurnReason()
    {
        if (closing || splitting || importingScreen || restoringMainSnapshot || !controller.Connected)
            return "The window is busy or not connected.";
        if (displayedTab is null || ActiveLayout is not { } layout) return "Open a terminal screen first.";
        return layout.Panes.Count >= WorkspaceLayout.MaximumPanes
            ? $"The screen already has {WorkspaceLayout.MaximumPanes} panes; churn needs room for one more." : null;
    }

    private string? ChaosSessionChurnReason() =>
        !controller.Connected || ChaosShell() is null ? "No session host or shell is available." : null;

    private string? ChaosShell() => defaultShell is { } shell && controller.Shells.Contains(shell)
        ? shell : WorkspaceTabs.Preferred(controller.Shells);

    private void ChaosReport(ChaosVerdict verdict)
    {
        ChaosLog.Append(verdict.Summary);
        DevFocusedTerminal().Notify(verdict.Summary, !verdict.Pass);
    }

    // Exactly one run at a time. A window close cancels the run through chaosLifetime.
    private async Task ChaosGuardedAsync(Func<CancellationToken, Task<ChaosVerdict>> run)
    {
        if (chaosRunning || closing) return;
        chaosRunning = true;
        ChaosHookClose();
        using var activity = statusBar.Activity.Begin("Running chaos test…", animate: false);
        try { ChaosReport(await run(chaosLifetime.Token)); }
        catch (OperationCanceledException) when (chaosLifetime.IsCancellationRequested) { }
        finally { chaosRunning = false; }
    }

    private void ChaosHookClose()
    {
        if (chaosHooked) return;
        chaosHooked = true;
        Closed += (_, _) =>
        {
            chaosLifetime.Cancel();
            chaosFlood?.Cancel();
            chaosHud.Stop();
        };
    }

    // ---- Flood ----

    private async Task ChaosFloodAsync(int lines)
    {
        var target = DevFocusedTerminal();
        if (ChaosFlood.Unavailable(target.Shell, target.CanWrite, chaosFlood is not null) is { } reason)
        {
            target.Notify(reason, true);
            return;
        }
        if (lines >= ChaosFlood.Large && !await ConfirmAsync("Flood 1,000,000 lines",
            $"Print one million lines in {target.Label}. The terminal stays busy for minutes and the app may slow down. " +
            "Dev · Stop flood interrupts it, and it stops by itself after " +
            $"{ChaosFlood.Ceiling(lines).TotalMinutes:0} minutes.", "Flood", ConfirmationKind.Destructive)) return;
        // The dialog gave focus away for a while; keep the terminal that was asked for.
        target = DevScreenTerminals().FirstOrDefault(item => item.Id == target.Id) ?? target;
        // Another flood may have started while the dialog was open.
        if (chaosFlood is not null)
        {
            target.Notify("A flood is already running. Stop it first.", true);
            return;
        }
        var tag = Random.Shared.Next(100_000, 1_000_000);
        // Reserve the slot before the first await so a second invocation cannot slip in while typing.
        var cancel = chaosFlood = new CancellationTokenSource();
        chaosFloodTarget = target;
        if (ChaosFlood.Build(target.Shell, lines, tag) is not { } command || !await target.TypeAsync(command))
        {
            chaosFlood = null;
            chaosFloodTarget = null;
            cancel.Dispose();
            target.Notify("Could not type the flood command.", true);
            return;
        }
        ChaosHookClose();
        target.Notify($"Flooding {lines:N0} lines. Dev · Stop flood interrupts.");
        _ = UiCommand.RunAsync(() => ChaosWatchFloodAsync(target, lines, tag, cancel), "Dev flood watcher");
    }

    private async Task ChaosWatchFloodAsync(DevTerminal target, int lines, int tag, CancellationTokenSource cancel)
    {
        using var activity = statusBar.Activity.Begin($"Flood · {target.Label} · Dev · Stop flood", animate: false);
        var clock = Stopwatch.StartNew();
        var ceiling = ChaosFlood.Ceiling(lines);
        var marker = ChaosFlood.Marker(tag);
        try
        {
            while (!cancel.IsCancellationRequested && !closing)
            {
                await Task.Delay(250, cancel.Token);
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
        finally
        {
            if (ReferenceEquals(chaosFlood, cancel))
            {
                chaosFlood = null;
                chaosFloodTarget = null;
            }
            cancel.Dispose();
        }
    }

    private async Task ChaosStopFloodAsync()
    {
        if (chaosFlood is not { } cancel || chaosFloodTarget is not { } target) return;
        if (!await target.TypeAsync(ChaosFlood.Interrupt))
        {
            // Keep the watcher alive: its ceiling still interrupts the flood later.
            target.Notify("Could not send Ctrl+C. The flood is still running.", true);
            return;
        }
        cancel.Cancel();
        target.Notify("Flood interrupted.");
    }

    // ---- Churn ----

    private Task ChaosChurnPanesAsync() => ChaosGuardedAsync(async ct =>
    {
        var tab = displayedTab!.Value;
        var baseline = ActiveLayout!.Panes.Select(pane => pane.PaneId).ToHashSet();
        var created = new List<ChaosSession>();
        var verdict = await ChaosChurn.RunAsync("Churn panes", ChaosChurn.PaneCycles, ChaosChurn.PaneCycles,
            () => ActiveLayout?.Panes.Count ?? 0,
            (_, token) => ChaosPaneCycleAsync(tab, baseline, created, token),
            async () => (await ChaosLeakedAsync(controller, created, ct)).Count,
            message => DevFocusedTerminal().Notify(message), ct);
        if (verdict.Leaked > 0)
        {
            await using var cleaner = new SessionController();
            await cleaner.StartAsync();
            if (cleaner.Connected) await ChaosCleanupAsync(cleaner, created, ct);
        }
        return verdict;
    });

    // One split and one close. Returns null when the screen is back to its initial state.
    private async Task<string?> ChaosPaneCycleAsync(Guid tab, HashSet<Guid> baseline, List<ChaosSession> created,
        CancellationToken ct)
    {
        if (closing || displayedTab != tab || ActiveLayout is not { } layout) return "the screen changed";
        if (layout.Panes.Count >= WorkspaceLayout.MaximumPanes) return "no room for another pane";
        await SplitWorkspaceAsync(WorkspaceAxis.Vertical);
        var added = ActiveLayout?.Panes.Where(pane => !baseline.Contains(pane.PaneId)).ToArray() ?? [];
        if (added.Length != 1 || !panes.TryGetValue(added[0].PaneId, out var view)) return "the split did not add one pane";
        var id = added[0].PaneId;
        // Removing a pane only detaches it, so end the shell this test started.
        if (view.Controller.Current is { } session) created.Add(new(session.Id, session.ProcessId, session.StartedUtcTicks));
        for (var attempt = 0; attempt < 3 && view.Controller.Current is { Exited: false }; attempt++)
        {
            if (view.Controller.Current is { CanWrite: true } writable)
                await view.Controller.CloseAsync(writable.Id, writable.Epoch);
            await Task.Delay(150, ct);
        }
        // The exit handler removes the pane on its own; fall back to doing it here.
        for (var wait = 0; wait < 30 && panes.ContainsKey(id); wait++) await Task.Delay(100, ct);
        if (panes.ContainsKey(id)) await RemovePaneAsync(id);
        return ActiveLayout?.Panes.Select(pane => pane.PaneId).ToHashSet().SetEquals(baseline) == true
            ? null : "the layout did not return to its initial state";
    }

    private Task ChaosChurnSessionsAsync() => ChaosGuardedAsync(async ct =>
    {
        var shell = ChaosShell()!;
        await using var creator = new SessionController();
        await creator.StartAsync();
        if (!creator.Connected || creator.Generation != controller.Generation)
            return new ChaosVerdict(false, "FAIL · churn sessions · could not reach the same session host");
        var created = new List<ChaosSession>();
        try
        {
            return await ChaosChurn.RunAsync("Churn sessions", ChaosChurn.SessionCycles, ChaosChurn.SessionCycles,
                () => ActiveLayout?.Panes.Count ?? 1,
                async (_, _) =>
                {
                    if (await ChaosSessions.OpenAsync(creator, shell) is not { } opened) return "could not create a terminal";
                    created.Add(opened);
                    return await ChaosSessions.CloseAsync(creator, opened) ? null : "could not close the test terminal";
                },
                async () => (await ChaosLeakedAsync(creator, created, ct)).Count,
                message => DevFocusedTerminal().Notify(message), ct);
        }
        finally { await ChaosCleanupAsync(creator, created, ct); }
    });

    // Created sessions that still exist on the host or still have a running process after a grace period.
    private static async Task<IReadOnlyList<ChaosSession>> ChaosLeakedAsync(SessionController owner,
        IReadOnlyList<ChaosSession> created, CancellationToken ct)
    {
        try { return await ChaosSessions.WaitForOrphansAsync(owner, created, TimeSpan.FromSeconds(5), ct); }
        catch (Exception error) when (error is InvalidOperationException or IOException) { return created; }
    }

    // Best effort: closes test sessions that survived. Only sessions the test created are touched.
    private static async Task ChaosCleanupAsync(SessionController owner, IReadOnlyList<ChaosSession> created, CancellationToken ct)
    {
        foreach (var session in await ChaosLeakedAsync(owner, created, ct))
        {
            try { await ChaosSessions.CloseAsync(owner, session); }
            catch (Exception error) when (error is InvalidOperationException or IOException) { }
        }
    }

    // ---- Fault injection ----

    private Task ChaosLossSelfTestAsync() => ChaosGuardedAsync(async ct =>
    {
        await using var probe = new SessionController();
        await probe.StartAsync();
        if (!probe.Connected || probe.Generation != controller.Generation)
            return new ChaosVerdict(false, "FAIL · connection loss · could not reach the same session host");
        var generation = probe.Generation;
        var created = new List<ChaosSession>();
        try
        {
            if (await ChaosSessions.OpenAsync(probe, ChaosShell()!) is not { } test)
                return new ChaosVerdict(false, "FAIL · connection loss · could not create a test terminal");
            created.Add(test);
            var clock = Stopwatch.StartNew();
            await probe.DevSimulateLossAsync();
            var elapsed = clock.Elapsed;
            var inventory = probe.Connected ? await probe.ReadSessionHostInventoryAsync(ct) : null;
            var survived = inventory?.Sessions.Any(session => session.Id == test.Id && !session.Exited) == true;
            var closed = false;
            if (survived)
            {
                closed = await ChaosSessions.CloseAsync(probe, test);
                closed &= (await ChaosLeakedAsync(probe, created, ct)).Count == 0;
            }
            return ChaosVerdict.ForConnectionLoss(probe.Connected, probe.Generation == generation, survived, closed, elapsed);
        }
        finally { if (probe.Connected) await ChaosCleanupAsync(probe, created, ct); }
    });

    private async Task ChaosLossFocusedAsync()
    {
        var target = DevFocusedTerminal();
        if (!await ConfirmAsync("Simulate host connection lost",
            $"Drop the app's connection to the session host for {target.Label}. The shell keeps running on the host " +
            "and the app should reconnect by itself. Other terminals that share this connection are interrupted too.",
            "Drop connection", ConfirmationKind.Destructive)) return;
        var clock = Stopwatch.StartNew();
        await target.Controller.DevSimulateLossAsync();
        target.Notify(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"Connection loss injected · {(target.Controller.Connected ? "reconnected" : "not reconnected")} after {clock.Elapsed.TotalSeconds:0.0} s"),
            !target.Controller.Connected);
    }

    private Task ChaosCpuOutageAsync()
    {
        var terminals = DevScreenTerminals();
        foreach (var item in terminals) item.Controller.DevReadingOutage.Start(chaosCpuOutage);
        DevFocusedTerminal().Notify($"CPU readings unavailable for {chaosCpuOutage.TotalSeconds:0} s.");
        // A restart extends the outage; only the timer that sees it over announces the restore.
        DispatcherTimer.RunOnce(() =>
        {
            if (closing || terminals.Any(item => item.Controller.DevReadingOutage.IsActive)) return;
            DevFocusedTerminal().Notify("CPU readings restored.");
        }, chaosCpuOutage);
        return Task.CompletedTask;
    }

    // ---- Frame HUD ----

    private Task ChaosToggleHud()
    {
        var host = AlDialogHost.For(this);
        ChaosHookClose();
        chaosHudShown = !chaosHudShown;
        if (chaosHudShown)
        {
            host.Children.Insert(Math.Min(1, host.Children.Count), chaosHud);
            chaosHud.Start(this);
        }
        else
        {
            chaosHud.Stop();
            host.Children.Remove(chaosHud);
        }
        return Task.CompletedTask;
    }
}
