using Avalonia.Controls;

namespace AL.Desktop;

// Close pane and Move to background of the pane window, by the same rule as the main window.
internal sealed partial class PaneWorkspaceWindow
{
    // True once the person closed the last pane: the window goes, and the saved layout must not bring the pane back.
    private bool emptied;
    private bool mayClose;
    private bool askingToClose;
    private readonly CancellationTokenSource systemShutsDown = new();
    private readonly PanesClosing panesClosing = new();

    /// <summary>Whether closing this window leaves the app without one. Checks replace it.</summary>
    internal Func<bool>? ClosesAsLastWindow { get; set; }

    // True when the close has to wait for the person. The window then closes again once they agree.
    private bool AskBeforeClosing(WindowCloseReason reason)
    {
        // Windows does not wait for an answer: an open question lets go.
        if (reason == WindowCloseReason.OSShutdown)
        {
            systemShutsDown.Cancel();
            return false;
        }
        if (askingToClose) return true;
        var running = directory.Sessions.Count(session => !session.Exited);
        if (mayClose || shutdown || closing || emptied || running == 0 ||
            !(ClosesAsLastWindow?.Invoke() ?? RunningTerminalsNotice.IsLastWindow(this, [])) ||
            RunningTerminalsNotice.Silenced) return false;
        askingToClose = true;
        _ = UiCommand.RunAsync(async () =>
        {
            try
            {
                mayClose = await RunningTerminalsNotice.ShowAsync(this, DialogTheme, running,
                    (text, severity) => Notify(text, severity), systemShutsDown.Token);
            }
            finally { askingToClose = false; }
            if (mayClose && !closing) Close();
        }, "Close pane window");
        return true;
    }

    /// <summary>The windows whose panes count beside those of this one. Checks replace them.</summary>
    internal Func<IEnumerable<IAgentWindow>> OpenTerminalWindows { get; set; } = AgentWindows.Open;

    private async Task ClosePaneAsync()
    {
        var id = layout.ActivePaneId;
        using var check = statusBar.Activity.Begin("Checking terminal…");
        var view = panes[id];
        var session = layout.Panes.Single(pane => pane.PaneId == id).SessionId;
        if (!directory.Connected && session is not null)
        {
            // Only the view goes: nothing can be ended, and there is nothing to choose.
            await DropPaneAsync(id);
            Notify(CloseNotices.Offline, NoticeSeverity.Warning);
            return;
        }
        IDisposable? ending = null;
        var own = view.Controller.Current;
        if ((own ?? directory.Sessions.FirstOrDefault(item => item.Id == session)) is { Exited: false } live)
        {
            var terminal = new ClosingTerminal(live.Id, AgentPaneTitle.For(live.Id, live.Shell), view.Controller,
                own is { CanWrite: true } && own.Id == live.Id);
            try
            {
                var kept = await TerminalCloser.RunAsync(this, DialogTheme, CloseScope.Pane, [terminal],
                    () => ReadShownElsewhereAsync(id, live.Id),
                    () => !closing && panes.GetValueOrDefault(id) == view,
                    () =>
                    {
                        check.Message = "Closing pane…";
                        ending = panesClosing.Begin([id]);
                    },
                    (text, severity) => { if (!closing) Notify(text, severity); });
                if (kept is null || kept.Contains(live.Id) || closing) return;
                await DropPaneAsync(id);
            }
            finally { ending?.Dispose(); }
            return;
        }
        await DropPaneAsync(id);
    }

    // The session, when another pane, another window or a saved session still has it.
    private async Task<IReadOnlySet<Guid>?> ReadShownElsewhereAsync(Guid closed, Guid session)
    {
        var open = OpenTerminalWindows().OfType<IWorkspaceWindow>().Where(window => !window.IsClosing)
            .Select(window => window.Workspace.Id).Append(Workspace.Id).ToHashSet();
        if (await SavedLayoutTerminals.TryReadAsync(directory.Generation, open) is not { } saved) return null;
        var shown = saved.Contains(session) ||
            layout.Panes.Any(pane => pane.PaneId != closed && pane.SessionId == session) ||
            OpenTerminalWindows().Any(window => !ReferenceEquals(window, this) && window.Shows(session));
        return shown ? new HashSet<Guid> { session } : new HashSet<Guid>();
    }

    private async Task MoveToBackgroundAsync()
    {
        var id = layout.ActivePaneId;
        var session = layout.Panes.Single(pane => pane.PaneId == id).SessionId;
        if (RefuseWithoutHost(session)) return;
        using var move = statusBar.Activity.Begin("Moving to background…");
        var live = panes[id].Controller.Current;
        await DropPaneAsync(id);
        if (!closing && live is { Exited: false })
            Notify($"{AgentPaneTitle.For(live.Id, live.Shell)} keeps running in background.", NoticeSeverity.Success);
    }

    // Leaving a terminal in background promises that it runs, which nothing confirms without the host.
    private bool RefuseWithoutHost(Guid? session)
    {
        if (directory.Connected || session is null) return false;
        Notify("Connect to the session host first. Nothing was closed.", NoticeSeverity.Warning);
        return true;
    }

    // Disposing the view frees the writer lease, so the terminal keeps running unless it was ended.
    private async Task DropPaneAsync(Guid id)
    {
        if (!panes.ContainsKey(id)) return;
        if (layout.Panes.Count > 1)
        {
            await RemovePaneViewAsync(id, null);
            return;
        }
        emptied = true;
        snapshotWriter.MarkDirty();
        Close();
    }
}
