using AL.Commands;
using AL.Session.Contracts;

namespace AL.Desktop;

// Close pane, Close screen, Move to background and End terminal. Menus, buttons, keys and commands come through here.
internal sealed partial class TerminalWindow
{
    // One action of the person at a time, so that there is never a second question.
    private bool closingPanes;
    /// <summary>A close, or its question, is under way. Another one is refused until it ends.</summary>
    internal bool ClosingPanes => closingPanes;
    // True once the person closed the last screen: the session then has no screens, and its saved layout says so.
    private bool sessionEmptied;
    private readonly PanesClosing panesClosing = new();

    /// <summary>The windows whose panes count beside those of this one. Checks replace them.</summary>
    internal Func<IEnumerable<IAgentWindow>> OpenTerminalWindows { get; set; } = AgentWindows.Open;

    /// <summary>A pane of a screen and the terminal that it shows.</summary>
    private readonly record struct ScreenPane(Guid Id, Guid? Session);

    /// <summary>Whether a screen showed, and the one that follows it.</summary>
    private readonly record struct ScreenPlace(bool Displayed, Guid? Next);

    // Taken before a terminal ends: its end alone can take the screen out of the window.
    private ScreenPlace PlaceOf(Guid screen) => new(displayedTab == screen, tabs.AdjacentView(screen, 1)?.ViewId);

    // False leaves everything as it is, and says why unless the window itself is going.
    private bool MayStartClose()
    {
        if (closing) return false;
        if (!closingPanes && !splitting && !restoringMainSnapshot && !importingScreen && !controller.Busy) return true;
        Notify(CloseNotices.Busy, NoticeSeverity.Information);
        return false;
    }

    // The screen or pane that a command names, when it is still there.
    private bool NothingToClose(IReadOnlyList<ScreenPane> chosen)
    {
        if (chosen.Count > 0) return false;
        Notify(CloseNotices.Changed, NoticeSeverity.Information);
        return true;
    }

    /// <summary>The pane that a command without a target acts on.</summary>
    private (Guid Screen, Guid Pane)? ActiveCloseTarget =>
        (displayedTab ?? tabs.FindSession(controller.Current?.Id)?.ViewId) is Guid screen
            ? (screen, layouts.GetValueOrDefault(screen)?.ActivePaneId ?? screen) : null;

    /// <summary>Closes one pane by the close rule. False when nothing was closed.</summary>
    internal Task<bool> ClosePaneAsync(Guid screen, Guid pane) => CloseByRuleAsync(screen, pane);

    /// <summary>Closes every pane of a screen by the close rule, with one question. False when nothing was closed.</summary>
    internal Task<bool> CloseScreenAsync(Guid screen) => CloseByRuleAsync(screen, null);

    private Task<bool> CloseActivePaneAsync() => ActiveCloseTarget is { } target
        ? ClosePaneAsync(target.Screen, target.Pane) : Task.FromResult(false);

    private Task<bool> MoveActivePaneToBackgroundAsync() => ActiveCloseTarget is { } target
        ? MoveToBackgroundAsync(target.Screen, target.Pane) : Task.FromResult(false);

    /// <summary>Removes a pane, or a whole screen, and leaves its terminals running. Nothing is asked.</summary>
    internal async Task<bool> MoveToBackgroundAsync(Guid screen, Guid? pane = null)
    {
        if (!MayStartClose() || !AllowsAction(CapabilityRegistry.DetachSession)) return false;
        var chosen = Chosen(screen, pane);
        if (NothingToClose(chosen) || RefuseWithoutHost(chosen)) return false;
        using var activity = statusBar.Activity.Begin("Moving to background…");
        closingPanes = true;
        try
        {
            var names = chosen.Where(item => LiveTerminal(item) is not null)
                .Select(item => CloseName(screen, item)).Distinct().ToArray();
            var captured = CaptureScreen(screen);
            await RemovePanesAsync(screen, chosen, PlaceOf(screen));
            RememberClosed(screen, captured);
            if (!closing && names.Length > 0)
                Notify($"{string.Join(", ", names)} {(names.Length == 1 ? "keeps" : "keep")} running in background.",
                    NoticeSeverity.Success);
            return true;
        }
        finally { closingPanes = false; }
    }

    private async Task<bool> CloseByRuleAsync(Guid screen, Guid? pane)
    {
        if (!MayStartClose() || !AllowsAction(CapabilityRegistry.DetachSession)) return false;
        var chosen = Chosen(screen, pane);
        if (NothingToClose(chosen)) return false;
        var closingLabel = pane is null ? "Closing screen…" : "Closing pane…";
        using var activity = statusBar.Activity.Begin(controller.Connected ? "Checking terminals…" : closingLabel);
        closingPanes = true;
        // Terminals whose writer lease was taken only to ask about them.
        var taken = new List<Guid>();
        IDisposable? ending = null;
        var captured = CaptureScreen(screen);
        try
        {
            if (!controller.Connected && chosen.Any(item => item.Session is not null))
            {
                // Only the view goes: nothing can be ended, and there is nothing to choose.
                await RemovePanesAsync(screen, chosen, PlaceOf(screen));
                RememberClosed(screen, captured);
                if (!closing) Notify(CloseNotices.Offline, NoticeSeverity.Warning);
                return true;
            }
            var generation = controller.Generation;
            var before = ScreenPanes(screen);
            bool StillCurrent() => !closing && !splitting && !restoringMainSnapshot && !importingScreen &&
                controller.Generation == generation && tabs.FindView(screen) is not null &&
                ScreenPanes(screen).SequenceEqual(before);
            var terminals = await ClosingTerminalsAsync(screen, chosen, taken);
            if (!StillCurrent())
            {
                if (!closing) Notify(CloseNotices.Changed, NoticeSeverity.Information);
                return false;
            }
            var closed = chosen.Select(item => item.Id).ToHashSet();
            var place = PlaceOf(screen);
            var kept = await TerminalCloser.RunAsync(this, DialogTheme,
                pane is null ? CloseScope.Screen : CloseScope.Pane, terminals,
                () => ReadShownElsewhereAsync(terminals, screen, closed), StillCurrent,
                () =>
                {
                    place = PlaceOf(screen);
                    activity.Message = closingLabel;
                    ending = panesClosing.Begin(closed);
                },
                (text, severity) => { if (!closing) Notify(text, severity); });
            if (kept is null || closing) return false;
            var removed = chosen.Where(item => item.Session is not Guid id || !kept.Contains(id)).ToArray();
            if (removed.Length == 0) return false;
            await RemovePanesAsync(screen, removed, place);
            RememberClosed(screen, captured);
            return true;
        }
        finally
        {
            ending?.Dispose();
            // A pane that stays on a screen which is not current gives back the lease taken for the question.
            foreach (var id in taken)
                if (!closing && controller.Current?.Id != id && ScreenPanes(screen).Any(item => item.Session == id))
                    await controller.ReleaseAsync(id);
            closingPanes = false;
        }
    }

    /// <summary>The explicit command: it asks, ends the terminal of the active pane and removes the pane.</summary>
    private async Task<bool> EndActiveTerminalAsync()
    {
        if (!MayStartClose() || ActiveCloseTarget is not { } at) return false;
        var holder = ActiveController;
        var capture = CaptureCommandTarget(ActiveViewId);
        if (holder.ActiveWriter is not { } target) return false;
        closingPanes = true;
        IDisposable? ending = null;
        try
        {
            if (!await TerminalEnder.ConfirmAsync(this, DialogTheme, holder.Current?.ProcessId) || closing) return false;
            using var activity = statusBar.Activity.Begin("Ending terminal…");
            if (CommandBlocker(capture) is not null || ActiveController != holder || holder.ActiveWriter != target)
            {
                Notify("The terminal changed while AL asked, so it was not ended.", NoticeSeverity.Warning);
                return false;
            }
            var pane = Chosen(at.Screen, at.Pane);
            var place = PlaceOf(at.Screen);
            var captured = CaptureScreen(at.Screen);
            ending = panesClosing.Begin([at.Pane]);
            var result = await TerminalEnder.EndAsync(holder, target.Id, onlyIfIdle: false);
            if (result is not (EndResult.Ended or EndResult.Gone))
            {
                if (!closing && result == EndResult.Controlled)
                    Notify("Another window controls this terminal, so it was not ended.", NoticeSeverity.Warning);
                return false;
            }
            if (!closing)
            {
                await RemovePanesAsync(at.Screen, pane, place);
                RememberClosed(at.Screen, captured);
            }
            return true;
        }
        finally
        {
            ending?.Dispose();
            closingPanes = false;
        }
    }

    private IReadOnlyList<ScreenPane> ScreenPanes(Guid screen)
    {
        var tab = tabs.FindView(screen);
        if (layouts.TryGetValue(screen, out var layout))
            return layout.Panes.Select(leaf => new ScreenPane(leaf.PaneId,
                panes.GetValueOrDefault(leaf.PaneId)?.Controller.Current?.Id ?? leaf.SessionId)).ToArray();
        // A screen that was never shown has its one pane only as a tab.
        return tab is { IsRestored: false } ? [new ScreenPane(tab.ViewId, tab.SessionId)] : [];
    }

    private IReadOnlyList<ScreenPane> Chosen(Guid screen, Guid? pane) =>
        ScreenPanes(screen).Where(item => pane is null || item.Id == pane).ToArray();

    // Leaving a terminal in background promises that it runs, which nothing confirms without the host.
    private bool RefuseWithoutHost(IReadOnlyList<ScreenPane> chosen)
    {
        if (controller.Connected || chosen.All(item => item.Session is null)) return false;
        Notify("Connect to the session host first. Nothing was closed.", NoticeSeverity.Warning);
        return true;
    }

    private SessionInfo? LiveTerminal(ScreenPane pane)
    {
        if (pane.Session is not Guid id) return null;
        var info = panes.GetValueOrDefault(pane.Id)?.Controller.Current is { } own && own.Id == id ? own
            : controller.Current is { } current && current.Id == id ? current
            : controller.Sessions.FirstOrDefault(session => session.Id == id);
        return info is { Exited: false } ? info : null;
    }

    private string CloseName(Guid screen, ScreenPane pane) =>
        paneNames.GetValueOrDefault(pane.Id) ??
        (layouts.TryGetValue(screen, out var layout) ? DisplayedPaneNames(layout).GetValueOrDefault(pane.Id) : null) ??
        (LiveTerminal(pane) is { } info ? AgentPaneTitle.For(info.Id, info.Shell) : "This terminal");

    private async Task<IReadOnlyList<ClosingTerminal>> ClosingTerminalsAsync(Guid screen, IReadOnlyList<ScreenPane> chosen,
        List<Guid> taken)
    {
        var terminals = new List<ClosingTerminal>();
        foreach (var shown in chosen.GroupBy(pane => pane.Session))
        {
            if (shown.Key is not Guid id || LiveTerminal(shown.First()) is null) continue;
            var holder = controller;
            var canWrite = false;
            foreach (var pane in shown)
            {
                if (panes.GetValueOrDefault(pane.Id) is { } view)
                {
                    // A read-only pane stays read-only, even when its lease is free.
                    if (view.Controller.Current is not { CanWrite: true } own || own.Id != id) continue;
                    (holder, canWrite) = (view.Controller, true);
                }
                else if (controller.Current is { } current && current.Id == id) canWrite |= current.CanWrite;
                // The primary terminal of a screen that is not the current one: ask as selecting it would.
                else if (controller.Sessions.Any(session => session.Id == id && session.CanWrite)) canWrite = true;
                else
                {
                    var hold = await controller.HoldAsync(id);
                    canWrite |= hold.Held;
                    if (hold.Taken) taken.Add(id);
                }
            }
            terminals.Add(new ClosingTerminal(id, CloseName(screen, shown.First()), holder, canWrite));
        }
        return terminals;
    }

    // The terminals of these that a pane which stays, another window or a saved session still has.
    private async Task<IReadOnlySet<Guid>?> ReadShownElsewhereAsync(IReadOnlyList<ClosingTerminal> terminals, Guid screen,
        IReadOnlySet<Guid> closed)
    {
        if (terminals.Count == 0) return new HashSet<Guid>();
        if (await SavedLayoutTerminals.TryReadAsync(controller.Generation, OpenSessions()) is not { } saved) return null;
        return terminals.Select(terminal => terminal.Id)
            .Where(id => saved.Contains(id) || ShownElsewhere(id, screen, closed)).ToHashSet();
    }

    private bool ShownElsewhere(Guid session, Guid screen, IReadOnlySet<Guid> closed) =>
        tabs.Views.Any(tab => ScreenPanes(tab.ViewId).Any(pane => pane.Session == session &&
            !(tab.ViewId == screen && closed.Contains(pane.Id)))) ||
        OpenTerminalWindows().Any(window => !ReferenceEquals(window, this) && window.Shows(session));

    // Takes the panes out of the screen. Their terminals keep running unless they were ended before this.
    private async Task RemovePanesAsync(Guid screen, IReadOnlyList<ScreenPane> removed, ScreenPlace place)
    {
        if (closing) return;
        var ids = removed.Select(pane => pane.Id).ToHashSet();
        var wholeScreen = ScreenPanes(screen).All(pane => ids.Contains(pane.Id));
        // The window leaves the terminals first: a primary terminal that stays attached would get a new screen.
        foreach (var pane in removed)
        {
            if (pane.Session is not Guid session) continue;
            // A split pane has its own connection, which its disposal closes. The window's own connection stays
            // while a primary pane that remains here needs it.
            var primary = !panes.ContainsKey(pane.Id);
            if (primary || !tabs.Views.Any(tab => ScreenPanes(tab.ViewId).Any(other => other.Session == session &&
                !(tab.ViewId == screen && ids.Contains(other.Id)))))
                await controller.ReleaseAsync(session);
        }
        if (closing) return;

        if (wholeScreen || tabs.FindView(screen) is null)
        {
            var next = tabs.RemoveView(screen);
            if (navigation.RestoredScreen == screen) navigation.RestoredScreen = null;
            await DisposeTabPanesAsync(screen);
            if (closing) return;
            sessionEmptied |= tabs.Views.Count == 0;
            navigation.ViewChanged();
            navigation.Invalidate();
            Refresh();
            // A screen that was selected meanwhile stays.
            if (place.Displayed && displayedTab is null && tabs.Views.Count > 0)
                await SelectViewAsync((next ?? tabs.FindView(place.Next) ?? tabs.Views[0]).ViewId);
        }
        else
        {
            foreach (var id in ids)
            {
                if (panes.ContainsKey(id)) await RemovePaneAsync(id, screen);
                else if (layouts.TryGetValue(screen, out var layout) && layout.TryClose(id, out var remaining))
                {
                    // The primary pane goes, and the screen stays with its other panes.
                    identities.Forget(id);
                    layouts[screen] = remaining;
                    tabs.KeepLayoutWithoutPrimary(screen);
                }
            }
            if (closing) return;
            if (place.Displayed && tabs.FindView(screen) is { IsRestored: true }) navigation.RestoredScreen = screen;
            navigation.ViewChanged();
            navigation.Invalidate();
            Refresh();
        }
        MarkMainSnapshotDirty();
        if (!alcPanel.IsVisible && !tools.IsVisible) ActiveTerminal.Focus();
        await controller.RefreshListAsync();
        if (!closing) BackgroundTerminalsChanged();
    }
}
