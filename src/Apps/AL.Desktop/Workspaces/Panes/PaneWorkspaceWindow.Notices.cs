namespace AL.Desktop;

// This window has its own notices and its own bar.
internal sealed partial class PaneWorkspaceWindow : INoticeWindow
{
    private StatusBarView statusBar = null!;
    private HostReconnect reconnect = null!;

    internal NoticeLog Notices { get; } = new(TimeProvider.System);

    public void Notify(string text, NoticeSeverity severity, NoticeAction? action = null) =>
        Notices.Post(text, severity, action);

    // No action for the host limit here: this window has no Explorer, and its terminal box already lists every terminal.
    private void ReportFromTerminal(string text, NoticeSeverity severity, bool sessionLimit = false) =>
        Notify(text, severity);

    private StatusBarView BuildStatusBar()
    {
        statusBar = new StatusBarView(brushes.StatusBar, showAsk: false);
        reconnect = new(directory, Notices, () => { if (!closing) RefreshStatusBar(); });
        // Not behind the guard of the pane operations, which would drop the click. The reconnection has its own.
        statusBar.Reconnect += async () => await UiCommand.RunAsync(reconnect.RunAsync, "Reconnect");
        statusBar.Dismiss += Notices.Dismiss;
        statusBar.Expired += RefreshStatusBar;
        statusBar.HistoryRequested += () =>
        {
            statusBar.ShowHistory(Notices.History);
            Notices.MarkRead();
        };
        statusBar.ActionRequested += async action => await UiCommand.RunAsync(action.Run, action.Label);
        Notices.Changed += RefreshStatusBar;
        RefreshStatusBar();
        return statusBar;
    }

    private void RefreshStatusBar()
    {
        if (closing) return;
        var dialog = Content is AlDialogHost { IsOpen: true };
        statusBar.Activity.IsVisible = !dialog;
        statusBar.Show(new(dialog ? null : PaneDestination(), Notices.Current, 0, reconnect.Offline, directory.Busy, Notices.Unseen),
            Notices.ExpiresIn);
    }

    private string? PaneDestination()
    {
        if (tools.IsKeyboardFocusWithin) return "Pane tools";
        if (!panes.TryGetValue(layout.ActivePaneId, out var pane)) return null;
        var controller = pane.Controller;
        if (pane.Header.IsKeyboardFocusWithin) return "Pane actions";
        var state = PaneHeader.PendingRole(controller) ??
            WindowFocusController.InputDestination(false, false, false, null, controller);
        if (state is not null || !pane.Terminal.IsFocused) return state;
        return controller.Current is { } current ? $"Keys go to {AgentPaneTitle.For(current.Id, current.Shell)} · PID {current.ProcessId}" : null;
    }
}
