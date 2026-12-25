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
        statusBar = new StatusBarView(brushes.StatusBar);
        reconnect = new(directory, Notices, () => { if (!closing) RefreshStatusBar(); });
        // Not behind the guard of the pane operations, which would drop the click. The reconnection has its own.
        statusBar.Reconnect += async () => await UiCommand.RunAsync(reconnect.RunAsync, "Reconnect");
        statusBar.Dismiss += Notices.Dismiss;
        statusBar.Expired += RefreshStatusBar;
        statusBar.HistoryRequested += () => statusBar.ShowHistory(Notices.History);
        statusBar.ActionRequested += async action => await UiCommand.RunAsync(action.Run, action.Label);
        Notices.Changed += RefreshStatusBar;
        RefreshStatusBar();
        return statusBar;
    }

    private void RefreshStatusBar() => statusBar.Show(
        new(null, Notices.Current, 0, reconnect.Offline, directory.Busy), Notices.ExpiresIn);
}
