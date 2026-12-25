using Avalonia.Controls;

namespace AL.Desktop;

// Close pane and Move to background of the pane window, by the same rule as the main window.
internal sealed partial class PaneWorkspaceWindow
{
    // True once the person closed the last pane: the window goes, and the saved layout must not bring the pane back.
    private bool emptied;
    private bool mayClose;
    private bool askingToClose;

    /// <summary>Whether closing this window leaves the app without one. Checks replace it.</summary>
    internal Func<bool>? ClosesAsLastWindow { get; set; }

    // True when the close has to wait for the person. The window then closes again once they agree.
    private bool AskBeforeClosing(WindowCloseReason reason)
    {
        if (askingToClose) return true;
        var running = directory.Sessions.Count(session => !session.Exited);
        if (mayClose || shutdown || closing || emptied || reason == WindowCloseReason.OSShutdown || running == 0 ||
            !(ClosesAsLastWindow?.Invoke() ?? RunningTerminalsNotice.IsLastWindow(this)) ||
            RunningTerminalsNotice.Silenced) return false;
        askingToClose = true;
        _ = UiCommand.RunAsync(async () =>
        {
            try
            {
                mayClose = await RunningTerminalsNotice.ShowAsync(this, DialogTheme, running,
                    (text, severity) => Notify(text, severity));
            }
            finally { askingToClose = false; }
            if (mayClose) Close();
        }, "Close pane workspace");
        return true;
    }

    /// <summary>The windows whose panes count beside those of this one. Checks replace them.</summary>
    internal Func<IEnumerable<IAgentWindow>> OpenTerminalWindows { get; set; } = AgentWindows.Open;

    private async Task ClosePaneAsync()
    {
        var id = layout.ActivePaneId;
        var view = panes[id];
        var session = layout.Panes.Single(pane => pane.PaneId == id).SessionId;
        if (RefuseWithoutHost(session)) return;
        var own = view.Controller.Current;
        if ((own ?? directory.Sessions.FirstOrDefault(item => item.Id == session)) is { Exited: false } live)
        {
            var elsewhere = layout.Panes.Any(pane => pane.PaneId != id && pane.SessionId == live.Id) ||
                OpenTerminalWindows().Any(window => !ReferenceEquals(window, this) && window.Shows(live.Id));
            var terminal = new ClosingTerminal(live.Id, AgentPaneTitle.For(live.Id, live.Shell), view.Controller,
                own is { CanWrite: true } && own.Id == live.Id, elsewhere);
            var kept = await TerminalCloser.RunAsync(this, DialogTheme, CloseScope.Pane, [terminal],
                () => !closing && panes.GetValueOrDefault(id) == view,
                (text, severity) => { if (!closing) Notify(text, severity); });
            if (kept is null || kept.Contains(live.Id) || closing) return;
        }
        await DropPaneAsync(id);
    }

    private async Task MoveToBackgroundAsync()
    {
        var id = layout.ActivePaneId;
        var session = layout.Panes.Single(pane => pane.PaneId == id).SessionId;
        if (RefuseWithoutHost(session)) return;
        var live = panes[id].Controller.Current;
        await DropPaneAsync(id);
        if (!closing && live is { Exited: false })
            Notify($"{AgentPaneTitle.For(live.Id, live.Shell)} keeps running in background.", NoticeSeverity.Success);
    }

    private bool RefuseWithoutHost(Guid? session)
    {
        if (directory.Connected || session is null) return false;
        Notify("Connect to the session host first. Nothing was closed.", NoticeSeverity.Warning);
        return true;
    }

    // Disposing the view frees the writer lease, so the terminal keeps running unless it was ended.
    private async Task DropPaneAsync(Guid id)
    {
        if (layout.Panes.Count > 1)
        {
            await RemovePaneViewAsync(id, null);
            return;
        }
        emptied = true;
        snapshotDirty = true;
        Close();
    }
}
