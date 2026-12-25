namespace AL.Desktop;

/// <summary>The two layouts after a pane went from one screen to another.</summary>
internal static class PaneToScreenMove
{
    /// <param name="remaining">Null when the pane was the only one of its screen.</param>
    /// <param name="joined">The pane sits to the right of the active pane of the other screen and is selected.</param>
    internal static bool TryPlan(WorkspaceLayout source, Guid paneId, WorkspaceLayout destination, Guid splitId,
        out WorkspaceLayout? remaining, out WorkspaceLayout joined)
    {
        remaining = null;
        joined = destination;
        if (source.Panes.FirstOrDefault(pane => pane.PaneId == paneId) is not { } moved ||
            !destination.TrySplit(destination.ActivePaneId, moved, splitId, WorkspaceAxis.Horizontal, 50, out joined))
            return false;
        if (source.TryClose(paneId, out var rest)) remaining = rest;
        return true;
    }
}

internal sealed partial class TerminalWindow
{
    private IReadOnlyList<PaneScreenChoice> OtherScreens(Guid paneId) => tabs.Views
        .Select((tab, index) => (tab.ViewId, Index: index))
        .Where(screen => layouts.GetValueOrDefault(screen.ViewId)?.Panes.Any(leaf => leaf.PaneId == paneId) != true)
        .Select(screen => new PaneScreenChoice(screen.ViewId, ScreenTitle(screen.ViewId, screen.Index),
            layouts.GetValueOrDefault(screen.ViewId)?.Panes.Count == WorkspaceLayout.MaximumPanes))
        .ToArray();

    // The view and its controller stay, so the terminal keeps running and keeps its writer.
    private async Task MovePaneToScreenAsync(Guid paneId, Guid destination)
    {
        if (closing || splitting || importingScreen || restoringMainSnapshot || controller.Busy ||
            displayedTab is not Guid source || source == destination || !panes.ContainsKey(paneId) ||
            ActiveLayout is not { } layout || tabs.FindView(destination) is not { } tab) return;
        var target = layouts.GetValueOrDefault(destination);
        // A screen that was never shown has its one pane only as a tab.
        if (target is null && !WorkspaceLayout.TryRestore(new WorkspacePane(tab.ViewId, tab.SessionId), tab.ViewId, out target))
            return;
        if (!PaneToScreenMove.TryPlan(layout, paneId, target, Guid.NewGuid(), out var remaining, out var joined))
        {
            Notify("The other screen has no room for this pane.", NoticeSeverity.Warning);
            return;
        }
        splitting = true;
        try
        {
            // The view leaves the old screen before the new one shows it.
            var shown = screenViews.GetValueOrDefault(source);
            if (remaining is null)
            {
                shown?.ClearLayout();
                layouts.Remove(source);
                snapshotMap.Remove(source);
                screenOrigins.Remove(source);
                screenNames.Remove(source);
                tabs.RemoveView(source);
                if (navigation.RestoredScreen == source) navigation.RestoredScreen = null;
            }
            else
            {
                layouts[source] = remaining;
                shown?.ShowLayout(remaining);
            }
            layouts[destination] = joined;
            screenViews.GetValueOrDefault(destination)?.ShowLayout(joined);
            search.Dismiss(false);
            navigation.ViewChanged();
            navigation.Invalidate();
            Refresh();
            MarkMainSnapshotDirty();
            RememberMovedLayout();
        }
        finally { splitting = false; }
        await SelectViewAsync(destination);
        if (closing) return;
        ActivateWorkspacePane(paneId);
        ActiveTerminal.Focus();
    }
}
