using System.Diagnostics;

namespace AL.Desktop;

internal sealed record DevPaneActions(Func<Action<Pane>, Task<Pane?>> Split, Func<Guid, Guid, Task> Remove);

internal sealed class DevChurn(DevTerminals terminals, IWindowLife life, IPanes panes, WindowPhases phases,
    SessionController host, LaunchDefaults defaults, DevPaneActions actions)
{
    private static readonly ChaosVerdict NoHost = new(false, "FAIL · no session host or shell is available");

    internal string? PaneReason()
    {
        if (life.Ending || phases.IsChangingLayout || !host.Connected)
            return "The window is busy or not connected.";
        if (panes.DisplayedScreen is null || panes.ActiveLayout is not { } layout) return "Open a terminal screen first.";
        return layout.Panes.Count >= WorkspaceLayout.MaximumPanes
            ? $"The screen already has {WorkspaceLayout.MaximumPanes} panes; churn needs room for one more." : null;
    }

    internal string? SessionReason() =>
        !host.Connected || Shell() is null ? "No session host or shell is available." : null;

    private string? Shell() => defaults.Shell is { } shell && host.Shells.Contains(shell)
        ? shell : WorkspaceTabs.Preferred(host.Shells);

    private bool SameHost(Guid generation) => !life.Ending && host.Connected && host.Generation == generation;

    internal async Task<ChaosVerdict> PanesAsync(CancellationToken ct)
    {
        if (PaneReason() is not null || panes.DisplayedScreen is not { } tab || panes.ActiveLayout is not { } layout)
            return new(false, "FAIL · churn panes · the screen is unavailable");
        var generation = host.Generation;
        var baseline = layout.Panes.Select(pane => pane.PaneId).ToHashSet();
        var created = new List<ChaosSession>();
        var verdict = await ChaosChurn.RunAsync("Churn panes", ChaosChurn.PaneCycles, ChaosChurn.PaneCycles,
            () => panes.ActiveLayout?.Panes.Count ?? 0,
            (_, token) => PaneCycleAsync(tab, generation, baseline, created, token),
            async () => (await LeakedAsync(host, created, ct)).Count,
            message => terminals.Focused().Notify(message), ct);
        if (verdict.Leaked > 0 && SameHost(generation) && panes.DisplayedScreen == tab)
        {
            await using var cleaner = new SessionController();
            await cleaner.StartAsync();
            if (SameHost(generation)) await CleanupAsync(cleaner, created, generation);
        }
        return verdict;
    }

    // Only the pane returned by our split belongs to this run. An unrelated split can finish during an await.
    private async Task<string?> PaneCycleAsync(Guid tab, Guid generation, HashSet<Guid> baseline,
        List<ChaosSession> created, CancellationToken ct)
    {
        bool OriginalScreen() => SameHost(generation) && panes.DisplayedScreen == tab;
        bool OriginalLayout() => OriginalScreen() &&
            panes.ActiveLayout?.Panes.Select(pane => pane.PaneId).ToHashSet().SetEquals(baseline) == true;

        if (!OriginalLayout() || PaneReason() is not null) return "the screen changed";
        ChaosSession? installed = null;
        var view = await actions.Split(pane =>
        {
            if (pane.Controller.Current is { } session) installed = ChaosSession.From(session);
        });
        if (view is null || installed is not { } test || baseline.Contains(view.PaneId))
            return "the split did not add one pane";
        var id = view.PaneId;
        var controller = view.Controller;
        created.Add(test);
        bool OwnPane() => OriginalScreen() && panes.Views.GetValueOrDefault(id) == view &&
            controller.Generation == generation && panes.ActiveLayout?.Panes.Any(item => item.PaneId == id &&
                (item.SessionId is null || item.SessionId == test.Id)) == true;

        for (var attempt = 0; attempt < 3 && controller.Current is { Exited: false } session; attempt++)
        {
            if (!OwnPane() || !test.Matches(session) || !session.CanWrite) return "the test terminal changed";
            await controller.CloseAsync(session.Id, session.Epoch);
            await Task.Delay(150, ct);
        }

        // Give the exit handler a chance to remove the pane before detaching an exited test process.
        for (var wait = 0; wait < 30 && OwnPane(); wait++) await Task.Delay(100, ct);
        if (OwnPane() && (controller.Current is null || controller.Current is { Exited: true } exited && test.Matches(exited)))
            await actions.Remove(id, tab);
        return OriginalLayout() ? null : "the layout did not return to its initial state";
    }

    internal async Task<ChaosVerdict> SessionsAsync(CancellationToken ct)
    {
        if (life.Ending || !host.Connected || Shell() is not { } shell) return NoHost;
        var generation = host.Generation;
        await using var creator = new SessionController();
        await creator.StartAsync();
        if (!creator.Connected || creator.Generation != generation || !SameHost(generation))
            return new ChaosVerdict(false, "FAIL · churn sessions · could not reach the same session host");
        var created = new List<ChaosSession>();
        try
        {
            return await ChaosChurn.RunAsync("Churn sessions", ChaosChurn.SessionCycles, ChaosChurn.SessionCycles,
                () => panes.ActiveLayout?.Panes.Count ?? 1,
                async (_, _) =>
                {
                    if (!SameHost(generation) || creator.Generation != generation) return "the session host changed";
                    if (await ChaosSessions.OpenAsync(creator, shell) is not { } opened) return "could not create a terminal";
                    created.Add(opened);
                    return await ChaosSessions.CloseAsync(creator, opened) ? null : "could not close the test terminal";
                },
                async () => (await LeakedAsync(creator, created, ct)).Count,
                message => terminals.Focused().Notify(message), ct);
        }
        finally { await CleanupAsync(creator, created, generation); }
    }

    // Created sessions that still exist on the host or still have a running process after a grace period.
    private static async Task<IReadOnlyList<ChaosSession>> LeakedAsync(SessionController owner,
        IReadOnlyList<ChaosSession> created, CancellationToken ct)
    {
        try { return await ChaosSessions.WaitForOrphansAsync(owner, created, TimeSpan.FromSeconds(5), ct); }
        catch (Exception error) when (error is InvalidOperationException or IOException) { return created; }
    }

    // Best effort: closes test sessions that survived. Only sessions the test created are touched.
    private static async Task CleanupAsync(SessionController owner, IReadOnlyList<ChaosSession> created, Guid generation)
    {
        if (!owner.Connected || owner.Generation != generation || created.Count == 0) return;
        foreach (var session in await LeakedAsync(owner, created, CancellationToken.None))
        {
            if (!owner.Connected || owner.Generation != generation) return;
            try { await ChaosSessions.CloseAsync(owner, session); }
            catch (Exception error) when (error is InvalidOperationException or IOException) { }
        }
    }

    // ---- Fault injection ----

    internal async Task<ChaosVerdict> LossAsync(CancellationToken ct)
    {
        if (life.Ending || !host.Connected || Shell() is not { } shell) return NoHost;
        var generation = host.Generation;
        await using var probe = new SessionController();
        await probe.StartAsync();
        if (!probe.Connected || probe.Generation != generation || !SameHost(generation))
            return new ChaosVerdict(false, "FAIL · connection loss · could not reach the same session host");
        var created = new List<ChaosSession>();
        try
        {
            if (await ChaosSessions.OpenAsync(probe, shell) is not { } test)
                return new ChaosVerdict(false, "FAIL · connection loss · could not create a test terminal");
            created.Add(test);
            ct.ThrowIfCancellationRequested();
            var clock = Stopwatch.StartNew();
            await probe.DevSimulateLossAsync();
            var elapsed = clock.Elapsed;
            var inventory = probe.Connected ? await probe.ReadSessionHostInventoryAsync(ct) : null;
            var survived = probe.Generation == generation &&
                inventory?.Sessions.Any(session => test.Matches(session) && !session.Exited) == true;
            var closed = false;
            if (survived)
            {
                closed = await ChaosSessions.CloseAsync(probe, test);
                closed &= (await LeakedAsync(probe, created, ct)).Count == 0;
            }
            return ChaosVerdict.ForConnectionLoss(probe.Connected, probe.Generation == generation, survived, closed, elapsed);
        }
        finally { await CleanupAsync(probe, created, generation); }
    }
}
