using System.Diagnostics.CodeAnalysis;
using AL.Workspaces;

namespace AL.Desktop;

// Every pane owns its view and controller. Resolve both from the same layout selection.
internal sealed class WindowPaneState : IPanes
{
    internal Dictionary<Guid, WorkspaceLayout> Layouts { get; } = [];
    internal Dictionary<Guid, Pane> Views { get; } = [];
    public Guid? DisplayedScreen { get; internal set; }
    public WorkspaceLayout? ActiveLayout => DisplayedScreen is Guid id ? Layouts.GetValueOrDefault(id) : null;
    public Pane? ActivePane => ActiveLayout is { } layout ? Views.GetValueOrDefault(layout.ActivePaneId) : null;
    IReadOnlyDictionary<Guid, WorkspaceLayout> IPanes.Layouts => Layouts;
    IReadOnlyDictionary<Guid, Pane> IPanes.Views => Views;

    internal SessionController ResolveController(SessionController link) => ActivePane?.Controller ?? link;
    internal TerminalView ResolveTerminal(TerminalView none) => ActivePane?.Terminal ?? none;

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
        [NotNullWhen(true)] out Pane? removed)
    {
        next = null;
        removed = null;
        if (!Layouts.TryGetValue(screen, out var current) || !current.TryClose(paneId, out var updated) ||
            !Views.Remove(paneId, out removed)) return false;
        next = Layouts[screen] = updated;
        return true;
    }
}
