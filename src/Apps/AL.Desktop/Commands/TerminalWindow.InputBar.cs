using System.Linq;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private StatusBarView statusBar = null!;
    private string? inputDestination;
    private bool reconnecting;

    private StatusBarView BuildInputBar()
    {
        statusBar = new StatusBarView(
            new(Surface, ThemeBorder, Text, Muted, Accent, ThemeWarning, ThemeAlert), BuildWaitingAgents());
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

    private void RefreshStatusBar()
    {
        // A first connection and a reconnection that the person asked for are not a new loss.
        var offline = !controller.Connected && (!controller.Busy || reconnecting);
        statusBar.Show(new(inputDestination, Notices.Current, TerminalsInBackground(), offline, controller.Busy),
            Notices.ExpiresIn);
    }

    // Terminals of the host that no open window shows in a pane.
    private int TerminalsInBackground()
    {
        var windows = AgentWindows.Open().Append(this).ToArray();
        return controller.Sessions.Count(session => !session.Exited && !windows.Any(window => window.Shows(session.Id)));
    }

    private async Task ReconnectAsync()
    {
        if (closing || controller.Connected || controller.Busy) return;
        reconnecting = true;
        try
        {
            await controller.StartAsync();
            if (!closing && controller.Connected) Notify("Reconnected to the session host", NoticeSeverity.Success);
        }
        finally
        {
            reconnecting = false;
            if (!closing) Refresh();
        }
    }
}
