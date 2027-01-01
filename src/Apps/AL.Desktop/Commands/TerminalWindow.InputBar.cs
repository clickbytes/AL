using System.Linq;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private StatusBarView statusBar = null!;
    private string? inputDestination;
    private HostReconnect reconnect = null!;

    private StatusBarView BuildInputBar()
    {
        statusBar = new StatusBarView(
            new(Surface, ThemeBorder, Text, Muted, Accent, ThemeWarning, ThemeAlert), BuildWaitingAgents());
        reconnect = new(controller, Notices, () => { if (!closing) Refresh(); });
        statusBar.Reconnect += async () => await ReconnectAsync();
        HintShortcut(statusBar.Ask, "Ask AL", WorkspaceActionIds.AskAssistant);
        statusBar.Ask.Click += (_, _) =>
        {
            if (QuickAskVisible) DismissQuickAsk();
            else if (CommandsAvailable && !palette.IsVisible && !alcPanel.IsVisible && !search.IsVisible)
                _ = UiCommand.RunAsync(OpenAssistantAsync, "Ask AL");
        };
        statusBar.Dismiss += Notices.Dismiss;
        statusBar.Expired += RefreshStatusBar;
        statusBar.HistoryRequested += () =>
        {
            statusBar.ShowHistory(Notices.History);
            Notices.MarkRead();
        };
        statusBar.ActionRequested += async action => await UiCommand.RunAsync(action.Run, action.Label);
        statusBar.BackgroundRequested += async () => await ShowBackgroundTerminalsAsync();
        Notices.Changed += RefreshStatusBar;
        Activated += (_, _) => RefreshStatusBar();
        return statusBar;
    }

    private void ShowInputDestination(string? destination)
    {
        inputDestination = destination;
        RefreshStatusBar();
    }

    private void RefreshStatusBar() => statusBar.Show(new(inputDestination, Notices.Current, TerminalsInBackground(),
        reconnect.Offline, controller.Busy, Notices.Unseen), Notices.ExpiresIn);


    private Task ReconnectAsync() => closing ? Task.CompletedTask : reconnect.RunAsync();
}
