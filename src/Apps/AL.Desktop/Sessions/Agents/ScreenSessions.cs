namespace AL.Desktop;

/// <summary>What the panes of one screen are attached to, falling back to the saved bindings.</summary>
internal static class ScreenSessions
{
    internal static IEnumerable<Guid> SessionsOf(this IEnumerable<IOpenWindow> windows, Guid workspace) =>
        windows.Where(window => window.Workspace.Id == workspace)
            .SelectMany(window => window.Screens.Views.SelectMany(window.Panes.SessionsOf));

    internal static IEnumerable<Guid> SessionsOf(this IPanes panes, WorkspaceTab tab)
    {
        if (!panes.Layouts.TryGetValue(tab.ViewId, out var layout)) return [];
        return layout.Panes.Select(leaf => panes.Views.GetValueOrDefault(leaf.PaneId)?.Controller.Current?.Id
            ?? leaf.SessionId).OfType<Guid>();
    }
}
