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
