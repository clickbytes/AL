namespace AL.Desktop;

/// <summary>A window as the code of another window sees it.</summary>
internal interface IOpenWindow
{
    WorkspaceContext Workspace { get; }
    WorkspaceTabs Screens { get; }
    IPanes Panes { get; }
    WindowPhases Phases { get; }
    SessionController Host { get; }
    INavigator Navigator { get; }

    /// <summary>For work that hands something over, such as a screen: the same part of the other window takes it.</summary>
    WindowParts Parts { get; }
}

/// <summary>The windows that show and do not close, for work that spans them.</summary>
internal interface IOpenWindows
{
    IOpenWindow Own { get; }
    IReadOnlyList<IOpenWindow> All { get; }
}

internal static class OpenWindowSearch
{
    /// <summary>The first pane that shows the terminal, or null when it runs without one.</summary>
    internal static (IOpenWindow Window, Guid Screen, Guid Pane)? Find(this IOpenWindows windows, Guid session)
    {
        foreach (var window in windows.All)
        foreach (var screen in window.Screens.Views)
            if (window.Panes.Layouts.GetValueOrDefault(screen.ViewId)?.Panes
                .FirstOrDefault(pane => pane.SessionId == session) is { } found)
                return (window, screen.ViewId, found.PaneId);
        return null;
    }
}
