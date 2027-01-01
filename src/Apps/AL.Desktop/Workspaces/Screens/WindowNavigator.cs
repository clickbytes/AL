namespace AL.Desktop;

/// <summary>Navigate to a known terminal across windows or change the selection in this window.</summary>
internal sealed class WindowNavigator(IWindowLife life, IPanes panes, Action leavePage, Func<Guid, Task> showTerminal,
    Action<Guid?> selectScreen, Action<Guid> activate, Action<Guid> focus, Func<string, Task> openPage,
    Action restore, Action forward) : INavigator
{
    public Task ShowTerminalAsync(Guid sessionId) => life.Ending ? Task.CompletedTask : showTerminal(sessionId);

    public Task ShowScreenAsync(Guid? screen)
    {
        if (life.Ending) return Task.CompletedTask;
        leavePage();
        if (!life.Ending) selectScreen(screen);
        return Task.CompletedTask;
    }

    public void ActivatePane(Guid pane)
    {
        if (!life.Ending) activate(pane);
    }

    public void FocusPane(Guid pane)
    {
        if (!life.Ending) focus(pane);
    }

    public Task OpenPageAsync(string page) => life.Ending ? Task.CompletedTask : openPage(page);
    public void LeavePage() => leavePage();
    public void RestoreFocus() => restore();
    public void BringForward() => forward();

    // Insertion remains in this window. Prefer its writable binding over a viewer of the same session.
    internal (Guid Screen, Guid Pane)? LocalPane(IEnumerable<Guid> screens, Guid session, Func<Guid, bool> writable)
    {
        (Guid Screen, Guid Pane)? observer = null;
        foreach (var screen in screens)
        {
            if (!panes.Layouts.TryGetValue(screen, out var layout)) continue;
            foreach (var pane in layout.Panes)
            {
                if (pane.SessionId != session) continue;
                if (writable(pane.PaneId)) return (screen, pane.PaneId);
                observer ??= (screen, pane.PaneId);
            }
        }
        return observer;
    }
}
