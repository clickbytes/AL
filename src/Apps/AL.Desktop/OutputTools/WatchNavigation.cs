using AL.Workspaces;

namespace AL.Desktop;

internal sealed class WatchNavigation(ICommandRunner commands, SessionController host, IPanes panes,
    IOpenWindows windows, INavigator navigator, INotices notices, Func<Guid, WorkspaceSessionLink?> binding,
    Func<Guid, Task> goToSession, Func<Guid, Task> select)
{
    internal async Task GoToWatchedAsync(WatchedTerminal watch)
    {
        var target = watch.Target;
        var id = target.Session.Id;
        if (!commands.Available || !host.Connected || host.Generation != target.Generation)
        {
            notices.Refuse(CommandAvailability.Outdated);
            return;
        }
        if (windows.Find(id) is { } visible && visible.Window.Host.Generation == target.Generation)
        {
            await goToSession(id);
            return;
        }
        // A terminal that failed can leave a kept pane without a live binding.
        if (watch.Screen is Guid screen && watch.Pane is Guid pane && Kept(screen, pane))
        {
            navigator.LeavePage();
            navigator.BringForward();
            await navigator.ShowScreenAsync(screen);
            if (panes.DisplayedScreen == screen && Kept(screen, pane)) navigator.FocusPane(pane);
            return;
        }
        if (host.Sessions.Any(session => target.Matches(host.Generation, session))) await select(id);
        else notices.Refuse("This terminal is no longer available.");

        bool Kept(Guid screenId, Guid paneId) => binding(paneId) is { } kept &&
            kept.OwnerGeneration == target.Generation && kept.SessionId == id &&
            panes.Layouts.GetValueOrDefault(screenId)?.Panes.Any(p => p.PaneId == paneId && p.SessionId is null) == true;
    }
}
