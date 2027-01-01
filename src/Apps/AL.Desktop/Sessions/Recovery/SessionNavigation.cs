namespace AL.Desktop;

internal static class SessionNavigation
{
    /// <summary>Returns false when no open pane holds this terminal. Recheck the screen after switching.</summary>
    internal static async Task<bool> TryGoToSessionAsync(this IOpenWindows windows, Guid session)
    {
        if (windows.Find(session) is not var (window, screen, pane)) return false;
        var navigator = window.Navigator;
        navigator.LeavePage();
        navigator.BringForward();
        await navigator.ShowScreenAsync(screen);
        if (window.Panes.DisplayedScreen == screen) navigator.FocusPane(pane);
        navigator.RestoreFocus();
        return true;
    }
}
