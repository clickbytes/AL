namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private readonly StatusBarView statusBar;
    private StatusBarPresenter InputBar => field ??= new(statusBar, Notices, controller, Seen,
        TerminalsInBackground, Refresh);

    private void ConnectStatusBar()
    {
        InputBar.Bind(Shortcuts, () => QuickAskVisible, () => DismissQuickAsk(),
            () => CommandsAvailable && !palette.IsVisible && !alcPanel.IsVisible && !search.IsVisible,
            OpenAssistantAsync, ShowBackgroundTerminalsAsync);
        Activated += (_, _) => InputBar.Refresh();
    }

    private void ShowInputDestination(string? destination) => InputBar.ShowDestination(destination);
    private void RefreshStatusBar() => InputBar.Refresh();
    private Task ReconnectAsync() => InputBar.ReconnectAsync();
}
