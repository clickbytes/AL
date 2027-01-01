namespace AL.Desktop;

/// <summary>Navigation to a local terminal never hands the subsequent insertion to another window.</summary>
internal sealed class LocalTerminalSelection(SessionController host, WindowNavigator navigator, WindowNavigationState navigation,
    WorkspaceTabs tabs, IPanes panes, IScreenOpener opener, Func<Guid?, bool> selectScreen)
{
    /// <summary>Shows the pane of the terminal, or a new screen for one that no pane has.</summary>
    internal async Task SelectAsync(Guid? id)
    {
        if (host.Busy || host.Sessions.FirstOrDefault(entry => entry.Id == id) is not { } listed) return;
        navigator.LeavePage();
        if (!ShowPaneOf(listed.Id)) await opener.OpenAsync(PaneStart.Existing(listed));
    }

    // The destination shown by Send to and the actual selection use the same ordering.
    internal (Guid Screen, Guid Pane)? FindLocalPane(Guid session) =>
        navigator.LocalPane(tabs.Views.Select(view => view.ViewId), session,
            id => panes.Views.GetValueOrDefault(id)?.Controller.CanWrite == true);

    private bool ShowPaneOf(Guid session)
    {
        var found = FindLocalPane(session);
        if (found is not { } target || !selectScreen(target.Screen)) return false;
        navigator.FocusPane(target.Pane);
        return true;
    }

    internal Task CycleViewAsync(int direction)
    {
        var next = tabs.AdjacentView(navigation.SelectedScreen, direction)?.ViewId;
        if (next is null) return Task.CompletedTask;
        if (next != panes.DisplayedScreen) return navigator.ShowScreenAsync(next);
        navigator.LeavePage();
        return Task.CompletedTask;
    }
}
