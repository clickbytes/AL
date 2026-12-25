using AL.Workspaces;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private MenuItem RecoveryMenuItem()
    {
        var item = new MenuItem { Header = "After a restart…" };
        item.Click += async (_, _) => await OpenSessionRecoveryAsync();
        return item;
    }

    internal async Task OpenSessionRecoveryAsync()
    {
        if (!closing && await tools.OpenAsync("Sessions")) await catalogView.ShowRecoveryAsync(Workspace.Id);
    }

    private StartBlocker RecoveryBlocker(WorkspacePaneSnapshot saved) => ScreenProfileRecovery.Blocker(saved, OfferedShells);

    private async Task<string> StartSessionTerminalsAsync(Guid id)
    {
        var holder = id == Workspace.Id && tabs.Views.Count > 0 ? this : FindOpenWorkspace(id);
        if (holder is null)
        {
            var opened = await OpenCatalogEntryAsync(id);
            holder = FindOpenWorkspace(id);
            if (holder is null) return opened;
        }
        holder.FocusWorkspace();
        // A session can have several windows, and each has its own ended panes.
        var windows = OpenTerminalWindows().OfType<TerminalWindow>()
            .Where(window => window != holder && window.Workspace.Id == id && !window.closing && window.tabs.Views.Count > 0)
            .Prepend(holder).ToArray();
        await holder.StartEndedTerminalsAsync(windows);
        return "";
    }

    private async Task<string> RunRecoveryExtraAsync(Guid id, RecoveryExtra extra)
    {
        var holder = id == Workspace.Id ? this : OpenSessionWindows().FirstOrDefault(window => window.Workspace.Id == id);
        if (holder is null) return "Open this session to use these.";
        // The saved tool and the text to keep belong to the terminal, so the person has to see it.
        if (holder != this || extra == RecoveryExtra.SavedTool) holder.FocusWorkspace();
        switch (extra)
        {
            case RecoveryExtra.Settings:
                await holder.EditRecoverySettingsAsync();
                break;
            case RecoveryExtra.SavedTool:
                await holder.ReviewSavedToolAsync();
                break;
            case RecoveryExtra.KeepText:
                if (holder.ActiveController.ActiveWriter is null || holder.ActiveTerminal.SearchFrame is not { Alternate: false })
                    return "Take control of the terminal whose text you want to keep.";
                await holder.ArchiveTerminalAsync();
                break;
            case RecoveryExtra.ViewText:
                await holder.ViewArchiveAsync();
                break;
            default:
                await holder.DeleteArchiveAsync();
                break;
        }
        return "";
    }

    private bool CannotStartEnded =>
        closing || recoveringScreen || splitting || restoringMainSnapshot || importingScreen;

    /// <summary>
    /// Starts the ended terminals of every screen of the windows after one confirmation here, one screen after another.
    /// </summary>
    private async Task StartEndedTerminalsAsync(IReadOnlyList<TerminalWindow> windows)
    {
        if (windows.Any(window => window.CannotStartEnded)) return;
        if (windows.Any(window => !window.controller.Connected))
        {
            Notify("The session host is offline. No terminal was started.", NoticeSeverity.Warning);
            return;
        }
        var shown = windows.Select(window => (Window: window, Screen: window.displayedTab)).ToArray();
        foreach (var window in windows) window.recoveringScreen = true;
        try
        {
            if (await ReadRecoveryProfileAsync() is not { } settings || closing) return;
            // A terminal that panes of several screens or windows show starts once.
            var seen = new HashSet<WorkspaceSessionLink>();
            var screens = new List<(TerminalWindow Window, Guid Screen, IReadOnlyList<WorkspacePaneSnapshot> Panes)>();
            var skipped = new ScreenRecoveryPlan([], 0, 0);
            foreach (var window in windows)
            foreach (var screen in window.tabs.Views.Select(view => view.ViewId).ToArray())
            {
                if (!window.layouts.TryGetValue(screen, out var layout)) continue;
                var plan = window.PlanScreenProfileStarts(layout, window.controller.Generation);
                var mine = plan.Panes.Where(pane => seen.Add(pane.Session!)).ToArray();
                if (mine.Length > 0) screens.Add((window, screen, mine));
                skipped = skipped with
                {
                    Duplicates = skipped.Duplicates + plan.Duplicates + plan.Panes.Count - mine.Length,
                    Unavailable = skipped.Unavailable + plan.Unavailable, Agents = skipped.Agents + plan.Agents
                };
            }
            var all = screens.SelectMany(screen => screen.Panes).ToArray();
            if (all.Length == 0)
            {
                Notify("No ended terminal can be started." + skipped.SkippedPanes("Skipped"), NoticeSeverity.Information);
                return;
            }
            if (await ConfirmStartsAsync(all, settings, skipped) is not { } folders) return;

            var started = 0;
            var reasons = new HashSet<string>();
            foreach (var (window, screen, planned) in screens)
            {
                var generation = window.controller.Generation;
                if (window.closing || window.tabs.FindView(screen) is null) continue;
                await window.SelectViewAsync(screen);
                if (window.displayedTab != screen) continue;
                started += await window.StartPlannedAsync(screen, planned, folders, window.StillShown(screen, generation),
                    reasons);
                // Another window that shows the same ended terminal must not start it a second time.
                foreach (var link in planned.Select(pane => pane.Session!)
                             .Where(link => window.profileRecovery.Attempted(generation, link)))
                foreach (var other in windows) other.profileRecovery.RecordAttempt(generation, link);
            }
            if (closing) return;
            var result = $"Started {started} of {all.Length} planned terminals.";
            if (started < all.Length && reasons.Count > 0) result += " " + string.Join(" ", reasons);
            Notify(result + skipped.SkippedPanes("Skipped"),
                started < all.Length ? NoticeSeverity.Warning : NoticeSeverity.Success);
        }
        finally
        {
            try
            {
                foreach (var (window, before) in shown)
                    if (!window.closing && before is Guid screen && window.displayedTab != screen &&
                        window.tabs.FindView(screen) is not null)
                        await window.SelectViewAsync(screen);
            }
            finally
            {
                foreach (var window in windows) window.recoveringScreen = false;
            }
        }
    }
}
