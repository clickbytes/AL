using System.Diagnostics.CodeAnalysis;
using AL.Workspaces;

namespace AL.Desktop;

// A primary terminal lives directly on the window. Other panes own an independent
// view and controller. Resolve both from the same layout selection.
internal sealed class WindowPaneState
{
    internal Dictionary<Guid, WorkspaceLayout> Layouts { get; } = [];
    internal Dictionary<Guid, WorkspacePaneView> Views { get; } = [];
    internal Guid? DisplayedScreen { get; set; }
    internal WorkspaceLayout? ActiveLayout => DisplayedScreen is Guid id ? Layouts.GetValueOrDefault(id) : null;
    internal WorkspacePaneView? ActivePane => ActiveLayout is { } layout ? Views.GetValueOrDefault(layout.ActivePaneId) : null;
    internal SessionController ResolveController(SessionController primary) => ActivePane?.Controller ?? primary;
    internal TerminalView ResolveTerminal(TerminalView primary) => ActivePane?.Terminal ?? primary;

    internal bool TryActivate(WorkspaceScreenLayout? visible, Guid paneId, out Guid screen,
        [NotNullWhen(true)] out WorkspaceLayout? layout)
    {
        layout = null;
        screen = WorkspaceScreenLayoutOperations.Leaves(visible).FirstOrDefault(candidate =>
            Layouts.TryGetValue(candidate, out var owner) && owner.Panes.Any(leaf => leaf.PaneId == paneId));
        if (screen == Guid.Empty || !Layouts.TryGetValue(screen, out var current)) return false;
        if (DisplayedScreen == screen && paneId == current.ActivePaneId) return false;
        if (current.ActivePaneId != paneId && !current.TryActivate(paneId, out current)) return false;
        layout = Layouts[screen] = current;
        return true;
    }

    internal bool TryRemove(Guid screen, Guid paneId, [NotNullWhen(true)] out WorkspaceLayout? next,
        [NotNullWhen(true)] out WorkspacePaneView? removed)
    {
        next = null;
        removed = null;
        if (!Layouts.TryGetValue(screen, out var current) || !current.TryClose(paneId, out var updated) ||
            !Views.Remove(paneId, out removed)) return false;
        next = Layouts[screen] = updated;
        return true;
    }
}
