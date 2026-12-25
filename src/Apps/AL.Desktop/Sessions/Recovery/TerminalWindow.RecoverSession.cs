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
        await holder.StartEndedTerminalsAsync();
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

    /// <summary>Starts the ended terminals of every screen after one confirmation, one screen after another.</summary>
    private async Task StartEndedTerminalsAsync()
    {
        if (closing || recoveringScreen || splitting || restoringMainSnapshot || importingScreen) return;
        if (!controller.Connected)
        {
            Notify("The session host is offline. No terminal was started.", NoticeSeverity.Warning);
            return;
        }
        var generation = controller.Generation;
        var remembered = displayedTab;
        recoveringScreen = true;
        try
        {
            if (await ReadRecoveryProfileAsync() is not { } settings || closing) return;
            // A terminal that panes of several screens show starts once.
            var seen = new HashSet<WorkspaceSessionLink>();
            var screens = new List<(Guid Screen, IReadOnlyList<WorkspacePaneSnapshot> Panes)>();
            var skipped = new ScreenRecoveryPlan([], 0, 0);
            foreach (var screen in tabs.Views.Select(view => view.ViewId).ToArray())
            {
                if (!layouts.TryGetValue(screen, out var layout)) continue;
                var plan = PlanScreenProfileStarts(layout, generation);
                var mine = plan.Panes.Where(pane => seen.Add(pane.Session!)).ToArray();
                if (mine.Length > 0) screens.Add((screen, mine));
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
            foreach (var (screen, planned) in screens)
            {
                if (closing || controller.Generation != generation || tabs.FindView(screen) is null) break;
                await SelectViewAsync(screen);
                if (displayedTab != screen) break;
                started += await StartPlannedAsync(screen, planned, folders, StillShown(screen, generation), reasons);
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
                if (!closing && remembered is Guid before && displayedTab != before && tabs.FindView(before) is not null)
                    await SelectViewAsync(before);
            }
            finally { recoveringScreen = false; }
        }
    }
}
