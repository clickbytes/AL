namespace AL.Desktop;

internal sealed class StatusBarPresenter(StatusBarView statusBar, NoticeLog notices,
    SessionController controller, IWindowLife life, Func<int> background, Action refresh)
{
    private string? inputDestination;
    private readonly HostReconnect reconnect = new(controller, notices, () => { if (!life.Ending) refresh(); });

    internal void Bind(ShortcutBindings shortcuts, Func<bool> askVisible, Action dismissAsk,
        Func<bool> askAvailable, Func<Task> openAsk, Func<Task> showBackground)
    {
        statusBar.Reconnect += async () => await ReconnectAsync();
        shortcuts.HintShortcut(statusBar.Ask, "Ask AL", WorkspaceActionIds.AskAssistant);
        statusBar.Ask.Click += (_, _) =>
        {
            if (askVisible()) dismissAsk();
            else if (askAvailable())
                _ = UiCommand.RunAsync(openAsk, "Ask AL");
        };
        statusBar.Dismiss += notices.Dismiss;
        statusBar.Expired += Refresh;
        statusBar.HistoryRequested += () =>
        {
            statusBar.ShowHistory(notices.History);
            notices.MarkRead();
        };
        statusBar.ActionRequested += async action => await UiCommand.RunAsync(action.Run, action.Label);
        statusBar.BackgroundRequested += async () => await showBackground();
        notices.Changed += Refresh;
    }

    internal void ShowDestination(string? destination)
    {
        inputDestination = destination;
        Refresh();
    }

    internal void Refresh() => statusBar.Show(new(inputDestination, notices.Current, background(),
        reconnect.Offline, controller.Busy, notices.Unseen), notices.ExpiresIn);

    internal Task ReconnectAsync() => life.Ending ? Task.CompletedTask : reconnect.RunAsync();
}
