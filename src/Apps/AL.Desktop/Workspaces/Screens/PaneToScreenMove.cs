using System.Diagnostics.CodeAnalysis;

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

    /// <summary>The pane leaves its screen for one of its own. False for the only pane, which has one.</summary>
    internal static bool TryPlanAlone(WorkspaceLayout source, Guid paneId,
        [NotNullWhen(true)] out WorkspaceLayout? remaining, [NotNullWhen(true)] out WorkspaceLayout? alone)
    {
        remaining = alone = null;
        return source.Panes.FirstOrDefault(pane => pane.PaneId == paneId) is { } moved &&
            source.TryClose(paneId, out remaining) && WorkspaceLayout.TryRestore(moved, moved.PaneId, out alone);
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
    /// <param name="destination">Null for a new screen.</param>
    private async Task MovePaneToScreenAsync(Guid paneId, Guid? destination)
    {
        if (closing || Phases.IsChangingLayout || controller.Busy || displayedTab is not Guid source ||
            source == destination || !panes.ContainsKey(paneId) || ActiveLayout is not { } layout) return;
        using var moving = Phases.Enter(WindowPhase.Moving, Refuse);
        if (moving is null) return;
        var screen = destination ?? Guid.NewGuid();
        WorkspaceLayout? remaining, joined;
        if (destination is null)
        {
            if (!PaneToScreenMove.TryPlanAlone(layout, paneId, out remaining, out joined)) return;
        }
        else
        {
            if (!layouts.TryGetValue(screen, out var target)) return;
            if (!PaneToScreenMove.TryPlan(layout, paneId, target, Guid.NewGuid(), out remaining, out joined))
            {
                Notify("The other screen has no room for this pane.", NoticeSeverity.Warning);
                return;
            }
        }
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
        layouts[screen] = joined;
        if (destination is null) tabs.AddRestoredView(screen);
        screenViews.GetValueOrDefault(screen)?.ShowLayout(joined);
        search.Dismiss(false);
        navigation.ViewChanged();
        navigation.Invalidate();
        Refresh();
        MarkMainSnapshotDirty();
        RememberMovedLayout();
        moving.Dispose();
        await SelectViewAsync(screen);
        if (closing) return;
        ActivateWorkspacePane(paneId);
        ActiveTerminal.Focus();
    }
}
