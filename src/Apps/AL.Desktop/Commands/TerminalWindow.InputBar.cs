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
        statusBar.Dismiss += Notices.Dismiss;
        statusBar.Expired += RefreshStatusBar;
        statusBar.HistoryRequested += () => statusBar.ShowHistory(Notices.History);
        statusBar.ActionRequested += async action => await UiCommand.RunAsync(action.Run, action.Label);
        statusBar.BackgroundRequested += async () =>
        {
            if (await tools.ReturnToTerminalAsync() && !sidebar.IsVisible) ToggleOverview();
        };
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
        reconnect.Offline, controller.Busy), Notices.ExpiresIn);

    private int TerminalsInBackground() => BackgroundTerminals.Count(controller.Sessions,
        AgentWindows.Open().Append(this).Select(window => (Func<Guid, bool>)window.Shows).ToArray());

    private Task ReconnectAsync() => closing ? Task.CompletedTask : reconnect.RunAsync();
}
