using AL.Workspaces;
using Avalonia.Threading;

namespace AL.Desktop;

/// <summary>Acts in the window which owns an Explorer entry. A visible split keeps its screen layout.</summary>
internal sealed class ExplorerNavigation(IOpenWindows windows, ScreenLayoutState screens, Func<bool> visible,
    Action afterSelection)
{
    private readonly IOpenWindow owner = windows.Own;

    internal async Task OpenAsync(OverviewNode node)
    {
        if (owner.Phases.IsClosing || owner.Phases.IsRestoringLayout || !visible()) return;
        owner.Navigator.BringForward();
        if (node.Screen == Guid.Empty) windows.GoTo(owner.Workspace.Id);
        else await SelectAsync(node);
    }

    internal async Task OpenPaneMenuAsync(OverviewNode node)
    {
        await OpenAsync(node);
        if (owner.Phases.IsClosing || node.Pane is not Guid pane || owner.Panes.DisplayedScreen != node.Screen ||
            owner.Panes.ActiveLayout?.ActivePaneId != pane || !owner.Panes.Views.TryGetValue(pane, out var target)) return;
        Dispatcher.UIThread.Post(() => target.ContextMenu?.Open(target), DispatcherPriority.Loaded);
    }

    internal async Task SelectAsync(OverviewNode node)
    {
        var navigator = owner.Navigator;
        var panes = owner.Panes;
        if (Blocked || owner.Screens.FindView(node.Screen) is null) return;
        if (node.Pane is Guid pane && WorkspaceScreenLayoutOperations.Leaves(screens.Visible).Contains(node.Screen)
            && panes.Layouts.TryGetValue(node.Screen, out var layout) && layout.Panes.Any(leaf => leaf.PaneId == pane))
        {
            navigator.LeavePage();
            navigator.ActivatePane(pane);
        }
        else if (node.Screen != panes.DisplayedScreen) await navigator.ShowScreenAsync(node.Screen);
        else navigator.LeavePage();
        if (Blocked || panes.DisplayedScreen != node.Screen) return;
        if (node.Pane is Guid selected)
        {
            if (panes.ActiveLayout?.Panes.Any(leaf => leaf.PaneId == selected) != true) return;
            navigator.ActivatePane(selected);
        }
        afterSelection();
        navigator.RestoreFocus();
    }

    private bool Blocked => owner.Phases.IsClosing || owner.Host.Busy || owner.Phases.IsRearranging;

    /// <summary>A live attachment takes precedence over the saved terminal, and the current window comes first.</summary>
    internal static OverviewNode? FindTerminal(IOpenWindows windows, Guid session)
    {
        foreach (var window in windows.All.OrderByDescending(window => window == windows.Own))
        {
            if (window.Phases.IsRestoringLayout) continue;
            foreach (var (screen, layout) in window.Panes.Layouts)
            {
                var leaf = layout.Panes.FirstOrDefault(pane =>
                    (window.Panes.Views.GetValueOrDefault(pane.PaneId)?.Controller.Current?.Id ?? pane.SessionId) == session);
                if (leaf is not null && window.Screens.FindView(screen) is not null)
                    return new(window, screen, leaf.PaneId, "", "", false, 0);
            }
        }
        return null;
    }
}
