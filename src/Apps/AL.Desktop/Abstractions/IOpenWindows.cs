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
    IWindowPlace Place { get; }

    /// <summary>For work that hands something over, such as a screen: the same part of the other window takes it.</summary>
    WindowParts Parts { get; }

    /// <summary>Closes the window as its tab does. Its terminals keep running.</summary>
    void Close();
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

    /// <summary>The window that holds the screens of a session. One in the same place as the own window comes first.</summary>
    internal static IOpenWindow? Holding(this IOpenWindows windows, Guid session) =>
        windows.All.Where(window => window.Workspace.Id == session && !window.Phases.IsRestoringLayout &&
                window.Screens.Views.Count > 0)
            .OrderByDescending(window => windows.Own.Place.Sessions.Contains(window)).FirstOrDefault();

    /// <summary>Takes the person to the terminals of a session that is open.</summary>
    /// <returns>Its window, or null when none is open or it is being restored.</returns>
    internal static IOpenWindow? GoTo(this IOpenWindows windows, Guid session)
    {
        var target = session == windows.Own.Workspace.Id ? windows.Own : windows.Holding(session);
        if (target is null || target.Phases.IsClosing || target.Phases.IsRestoringLayout) return null;
        target.Navigator.LeavePage();
        target.Navigator.BringForward();
        target.Navigator.RestoreFocus();
        return target;
    }
}
