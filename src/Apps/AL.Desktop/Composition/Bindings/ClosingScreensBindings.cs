using AL.Commands;
using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed class ClosingScreensBindings(TerminalWindow ui)
{
    // One action of the person at a time, so that there is never a second question.
    internal bool closingPanes;

    /// <summary>A close, or its question, is under way. Another one is refused until it ends.</summary>
    internal bool ClosingPanes => closingPanes;

    // True once the person closed the last screen: the session then has no screens, and its saved layout says so.
    internal bool sessionEmptied;
    internal readonly PanesClosing panesClosing = new();

    /// <summary>A pane of a screen and the terminal that it shows.</summary>
    private readonly record struct ScreenPane(Guid Id, Guid? Session);

    /// <summary>Whether a screen showed, and the one that follows it.</summary>
    private readonly record struct ScreenPlace(bool Displayed, Guid? Next);

    // Taken before a terminal ends: its end alone can take the screen out of the window.
    private ScreenPlace PlaceOf(Guid screen) => new(ui.PaneUi.displayedTab == screen, ui.Toolbar.tabs.AdjacentView(screen, 1)?.ViewId);

    // False leaves everything as it is, and says why unless the window itself is going.
    internal bool MayStartClose()
    {
        if (ui.closing) return false;
        if (!closingPanes && !ui.Phases.IsChangingLayout && !ui.controller.Busy) return true;
        ui.Notify(CloseNotices.Busy, NoticeSeverity.Information);
        return false;
    }

    // The screen or pane that a command names, when it is still there.
    private bool NothingToClose(IReadOnlyList<ScreenPane> chosen)
    {
        if (chosen.Count > 0) return false;
        ui.Notify(CloseNotices.Changed, NoticeSeverity.Information);
        return true;
    }

    /// <summary>The pane that a command without a target acts on.</summary>
    private (Guid Screen, Guid Pane)? ActiveCloseTarget =>
        ui.PaneUi.displayedTab is Guid screen && ui.PaneUi.ActiveLayout is { } layout ? (screen, layout.ActivePaneId) : null;

    /// <summary>Closes one pane by the close rule. False when nothing was closed.</summary>
    internal Task<bool> ClosePaneAsync(Guid screen, Guid pane) => CloseByRuleAsync(screen, pane);

    /// <summary>Closes every pane of a screen by the close rule, with one question. False when nothing was closed.</summary>
    internal Task<bool> CloseScreenAsync(Guid screen) => CloseByRuleAsync(screen, null);

    internal Task<bool> CloseActivePaneAsync() => ActiveCloseTarget is { } target
        ? ClosePaneAsync(target.Screen, target.Pane) : Task.FromResult(false);

    internal Task<bool> MoveActivePaneToBackgroundAsync() => ActiveCloseTarget is { } target
        ? MoveToBackgroundAsync(target.Screen, target.Pane) : Task.FromResult(false);

    /// <summary>Removes a pane, or a whole screen, and leaves its terminals running. Nothing is asked.</summary>
    internal async Task<bool> MoveToBackgroundAsync(Guid screen, Guid? pane = null)
    {
        if (!MayStartClose()) return false;
        var chosen = Chosen(screen, pane);
        if (NothingToClose(chosen) || RefuseWithoutHost(chosen)) return false;
        using var activity = ui.statusBar.Activity.Begin("Moving to background…");
        closingPanes = true;
        try
        {
            var names = chosen.Where(item => LiveTerminal(item) is not null)
                .Select(item => CloseName(screen, item)).Distinct().ToArray();
            var captured = ui.Reopening.CaptureScreen(screen);
            await RemovePanesAsync(screen, chosen, PlaceOf(screen));
            ui.Reopening.RememberClosed(screen, captured);
            if (!ui.closing && names.Length > 0)
                ui.Notify($"{string.Join(", ", names)} {(names.Length == 1 ? "keeps" : "keep")} running in background.",
                    NoticeSeverity.Success);
            return true;
        }
        finally { closingPanes = false; }
    }

    private async Task<bool> CloseByRuleAsync(Guid screen, Guid? pane)
    {
        if (!MayStartClose()) return false;
        var chosen = Chosen(screen, pane);
        if (NothingToClose(chosen)) return false;
        var closingLabel = pane is null ? "Closing screen…" : "Closing pane…";
        using var activity = ui.statusBar.Activity.Begin(ui.controller.Connected ? "Checking terminals…" : closingLabel);
        closingPanes = true;
        IDisposable? ending = null;
        var captured = ui.Reopening.CaptureScreen(screen);
        try
        {
            if (!ui.controller.Connected && chosen.Any(item => item.Session is not null))
            {
                // Only the view goes: nothing can be ended, and there is nothing to choose.
                await RemovePanesAsync(screen, chosen, PlaceOf(screen));
                ui.Reopening.RememberClosed(screen, captured);
                if (!ui.closing) ui.Notify(CloseNotices.Offline, NoticeSeverity.Warning);
                return true;
            }
            var generation = ui.controller.Generation;
            var before = ScreenPanes(screen);
            bool StillCurrent() => !ui.closing && !ui.Phases.IsChangingLayout && ui.controller.Generation == generation &&
                ui.Toolbar.tabs.FindView(screen) is not null && ScreenPanes(screen).SequenceEqual(before);
            var terminals = ClosingTerminals(screen, chosen);
            var closed = chosen.Select(item => item.Id).ToHashSet();
            var place = PlaceOf(screen);
            var kept = await TerminalCloser.RunAsync(ui.Dialogs,
                pane is null ? CloseScope.Screen : CloseScope.Pane, terminals,
                () => ReadShownElsewhereAsync(terminals, screen, closed), StillCurrent,
                () =>
                {
                    place = PlaceOf(screen);
                    activity.Message = closingLabel;
                    ending = panesClosing.Begin(closed);
                },
                (text, severity) => { if (!ui.closing) ui.Notify(text, severity); });
            if (kept is null || ui.closing) return false;
            var removed = chosen.Where(item => item.Session is not Guid id || !kept.Contains(id)).ToArray();
            if (removed.Length == 0) return false;
            await RemovePanesAsync(screen, removed, place);
            ui.Reopening.RememberClosed(screen, captured);
            return true;
        }
        finally
        {
            ending?.Dispose();
            closingPanes = false;
        }
    }

    /// <summary>The explicit command: it asks, ends the terminal of the active pane and removes the pane.</summary>
    internal async Task<bool> EndActiveTerminalAsync()
    {
        if (!MayStartClose() || ActiveCloseTarget is not { } at) return false;
        var holder = ui.PaneUi.ActiveController;
        var capture = ui.InputUi.CaptureCommandTarget(ui.InputUi.ActiveViewId);
        if (holder.ActiveWriter is not { } target) return false;
        closingPanes = true;
        IDisposable? ending = null;
        try
        {
            if (!await TerminalEnder.ConfirmAsync(ui.Dialogs, holder.Current?.ProcessId) || ui.closing) return false;
            using var activity = ui.statusBar.Activity.Begin("Ending terminal…");
            if (ui.InputUi.CommandBlocker(capture) is not null || ui.PaneUi.ActiveController != holder || holder.ActiveWriter != target)
            {
                ui.Notify("The terminal changed while AL asked, so it was not ended.", NoticeSeverity.Warning);
                return false;
            }
            var pane = Chosen(at.Screen, at.Pane);
            var place = PlaceOf(at.Screen);
            var captured = ui.Reopening.CaptureScreen(at.Screen);
            ending = panesClosing.Begin([at.Pane]);
            var result = await TerminalEnder.EndAsync(holder, target.Id, onlyIfIdle: false);
            if (result is not (EndResult.Ended or EndResult.Gone))
            {
                if (!ui.closing && result == EndResult.Controlled)
                    ui.Notify("Another window controls this terminal, so it was not ended.", NoticeSeverity.Warning);
                return false;
            }
            if (!ui.closing)
            {
                await RemovePanesAsync(at.Screen, pane, place);
                ui.Reopening.RememberClosed(at.Screen, captured);
            }
            return true;
        }
        finally
        {
            ending?.Dispose();
            closingPanes = false;
        }
    }

    private IReadOnlyList<ScreenPane> ScreenPanes(Guid screen) => ui.PaneUi.layouts.TryGetValue(screen, out var layout)
        ? layout.Panes.Select(leaf => new ScreenPane(leaf.PaneId,
            ui.PaneUi.panes.GetValueOrDefault(leaf.PaneId)?.Controller.Current?.Id ?? leaf.SessionId)).ToArray()
        : [];

    private IReadOnlyList<ScreenPane> Chosen(Guid screen, Guid? pane) =>
        ScreenPanes(screen).Where(item => pane is null || item.Id == pane).ToArray();

    // Leaving a terminal in background promises that it runs, which nothing confirms without the host.
    private bool RefuseWithoutHost(IReadOnlyList<ScreenPane> chosen)
    {
        if (ui.controller.Connected || chosen.All(item => item.Session is null)) return false;
        ui.Notify("Connect to the session host first. Nothing was closed.", NoticeSeverity.Warning);
        return true;
    }

    private SessionInfo? LiveTerminal(ScreenPane pane)
    {
        if (pane.Session is not Guid id) return null;
        var info = ui.PaneUi.panes.GetValueOrDefault(pane.Id)?.Controller.Current is { } own && own.Id == id ? own
            : ui.controller.Sessions.FirstOrDefault(session => session.Id == id);
        return info is { Exited: false } ? info : null;
    }

    private string CloseName(Guid screen, ScreenPane pane) =>
        ui.PaneUi.paneNames.GetValueOrDefault(pane.Id) ??
        (ui.PaneUi.layouts.TryGetValue(screen, out var layout) ? ui.PaneUi.DisplayedPaneNames(layout).GetValueOrDefault(pane.Id) : null) ??
        (LiveTerminal(pane) is { } info ? ui.Services.Titles.For(info.Id, info.Shell) : "This terminal");

    // The pane that types into a terminal ends it. A terminal that none of these panes types into keeps running.
    private IReadOnlyList<ClosingTerminal> ClosingTerminals(Guid screen, IReadOnlyList<ScreenPane> chosen)
    {
        var terminals = new List<ClosingTerminal>();
        foreach (var shown in chosen.GroupBy(pane => pane.Session))
        {
            if (shown.Key is not Guid id || LiveTerminal(shown.First()) is null) continue;
            // A read-only pane stays read-only, even when its lease is free.
            var writer = shown.Select(pane => ui.PaneUi.panes.GetValueOrDefault(pane.Id)?.Controller)
                .LastOrDefault(owner => owner?.Current is { CanWrite: true } own && own.Id == id);
            terminals.Add(new ClosingTerminal(id, CloseName(screen, shown.First()), writer ?? ui.controller,
                writer is not null));
        }
        return terminals;
    }

    // The terminals of these that a pane which stays, another window or a saved session still has.
    private async Task<IReadOnlySet<Guid>?> ReadShownElsewhereAsync(IReadOnlyList<ClosingTerminal> terminals, Guid screen,
        IReadOnlySet<Guid> closed)
    {
        if (terminals.Count == 0) return new HashSet<Guid>();
        if (await SavedLayoutTerminals.TryReadAsync(ui.controller.Generation, ui.Explorer.OpenSessions()) is not { } saved) return null;
        return terminals.Select(terminal => terminal.Id)
            .Where(id => saved.Contains(id) || ShownElsewhere(id, screen, closed)).ToHashSet();
    }

    private bool ShownElsewhere(Guid session, Guid screen, IReadOnlySet<Guid> closed) =>
        ui.Toolbar.tabs.Views.Any(tab => ScreenPanes(tab.ViewId).Any(pane => pane.Session == session &&
            !(tab.ViewId == screen && closed.Contains(pane.Id)))) ||
        ui.OpenTerminalWindows().Any(window => !ReferenceEquals(window, ui) && window.Shows(session));

    // Takes the panes out of the screen. Their terminals keep running unless they were ended before this.
    private async Task RemovePanesAsync(Guid screen, IReadOnlyList<ScreenPane> removed, ScreenPlace place)
    {
        if (ui.closing) return;
        var ids = removed.Select(pane => pane.Id).ToHashSet();
        var wholeScreen = ScreenPanes(screen).All(pane => ids.Contains(pane.Id));
        await PaneDeparture.ReleaseAsync(ui.controller, removed.Select(pane => ui.PaneUi.panes.GetValueOrDefault(pane.Id)));
        if (ui.closing) return;
        if (wholeScreen || ui.Toolbar.tabs.FindView(screen) is null)
        {
            var next = ui.Toolbar.tabs.RemoveView(screen);
            if (ui.navigation.SelectedScreen == screen) ui.navigation.SelectedScreen = null;
            await ui.PaneUi.DisposeTabPanesAsync(screen);
            if (ui.closing) return;
            sessionEmptied |= ui.Toolbar.tabs.Views.Count == 0;
            ui.navigation.ViewChanged();
            ui.navigation.Invalidate();
            ui.Refresh();
            // A screen that was selected meanwhile stays.
            if (place.Displayed && ui.PaneUi.displayedTab is null && ui.Toolbar.tabs.Views.Count > 0)
                await ui.ScreenUi.SelectViewAsync((next ?? ui.Toolbar.tabs.FindView(place.Next) ?? ui.Toolbar.tabs.Views[0]).ViewId);
        }
        else
        {
            foreach (var id in ids) await ui.PaneUi.RemovePaneAsync(id, screen);
            if (ui.closing) return;
            if (place.Displayed && ui.Toolbar.tabs.FindView(screen) is not null) ui.navigation.SelectedScreen = screen;
            ui.navigation.ViewChanged();
            ui.navigation.Invalidate();
            ui.Refresh();
        }
        ui.Saving.MarkMainSnapshotDirty();
        if (!ui.alcPanel.IsVisible && !ui.tools.IsVisible) ui.PaneUi.ActiveTerminal.Focus();
        if (!ui.closing) ui.Explorer.BackgroundTerminalsChanged();
    }
}
