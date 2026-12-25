using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Threading;

namespace AL.Desktop;

// What the ends of terminals do to the panes of this window, by the same rule as the main window.
internal sealed partial class PaneWorkspaceWindow
{
    // Every terminal that the host has listed, so that one which goes away is still known.
    private readonly Dictionary<Guid, (SessionInfo Session, Guid Generation)> listed = new();
    private readonly HashSet<(Guid Pane, Guid Session)> goneAsked = [];

    private void KeepGonePanes()
    {
        if (closing || !directory.Connected) return;
        var generation = directory.Generation;
        foreach (var session in directory.Sessions) listed[session.Id] = (session, generation);
        var live = directory.Sessions.Select(session => session.Id).ToHashSet();
        foreach (var leaf in layout.Panes)
        {
            if (leaf.SessionId is not Guid id || live.Contains(id) || !listed.TryGetValue(id, out var was) ||
                panes.GetValueOrDefault(leaf.PaneId) is not { } view || view.Controller.Current?.Id == id ||
                !goneAsked.Add((leaf.PaneId, id))) continue;
            if (was.Generation != generation)
                ShowPaneEnd(leaf.PaneId, was.Session, was.Generation, null, null, hostRestarted: true);
            else _ = UiCommand.RunAsync(() => ShowGoneAsync(leaf.PaneId, was.Session, was.Generation),
                "Read how a terminal ended");
        }
    }

    private async Task ShowGoneAsync(Guid pane, SessionInfo session, Guid generation)
    {
        var end = await directory.ReadEndAsync(session.Id);
        ShowPaneEnd(pane, session, generation, end, end?.Frame);
    }

    /// <summary>For a terminal that ended before its pane attached, which reports no end of its own.</summary>
    private async Task<bool> ShowEarlyEndAsync(Guid pane, Guid session, Guid generation)
    {
        if (panes.GetValueOrDefault(pane)?.Controller.Current is { Exited: false }) return false;
        if (await directory.ReadEndAsync(session) is not { } end) return false;
        ShowPaneEnd(pane, new SessionInfo(session, end.Shell, 0, 0, 0, false, true), generation, end, end.Frame);
        return true;
    }

    private void ShowPaneEnd(Guid pane, SessionInfo session, Guid generation, SessionEnd? end, TerminalFrame? last,
        bool hostRestarted = false) =>
        // Disposal of a view waits for its output reader, which may be the caller.
        Dispatcher.UIThread.Post(() => _ = UiCommand.RunAsync(async () =>
        {
            // The close that ended this terminal removes the pane itself, and a start finishes showing it first.
            await panesClosing.Finished(pane);
            while (operating && !closing) await Task.Delay(50);
            if (closing || !layout.Panes.Any(leaf => leaf.PaneId == pane && leaf.SessionId == session.Id)) return;
            var name = AgentPaneTitle.For(session.Id, session.Shell);
            var account = PaneAgentProfile.For(session.Id, AgentSessionProfiles.Shared, savedPanes.GetValueOrDefault(pane));
            if (EndedPaneRule.Decide(session.Shell, name, end, hostRestarted, account is not null) is { } offer)
                await KeepEndedPaneAsync(pane, session, generation, offer, last);
            else if (layout.Panes.Count == 1)
            {
                // As after a close: the saved session does not bring the dead pane back.
                emptied = true;
                snapshotDirty = true;
                Close();
            }
            else await RemovePaneViewAsync(pane, null);
        }, "Close exited terminal"));

    private async Task KeepEndedPaneAsync(Guid pane, SessionInfo session, Guid generation, EndedPane offer,
        TerminalFrame? last)
    {
        if (!layout.TryUnbind(pane, session.Id, out var next)) return;
        var retired = panes[pane];
        var saved = savedPanes.GetValueOrDefault(pane);
        var kept = new WorkspacePaneSnapshot(pane, WindowRestorePlanner.NormalizeProfile(session.Shell),
            saved?.WorkingDirectoryId, retired.FontSizeOverride,
            generation == Guid.Empty ? saved?.Session : new WorkspaceSessionLink(generation, session.Id),
            saved?.DisplayName, AgentProfileId: PaneAgentProfile.For(session.Id, AgentSessionProfiles.Shared, saved));
        var typing = retired.Terminal.IsFocused;
        savedPanes[pane] = kept;
        restoredStates[pane] = WorkspaceRestoreStatus.Closed;
        panes.Remove(pane);
        layout = next;
        RefreshLayout();
        var view = panes[pane];
        // This window has no SSH profiles, so it can neither reconnect nor start SSH again.
        var shown = offer with
        {
            Actions = offer.Actions.Where(action => action != EndedPaneAction.Reconnect &&
                (session.Shell != "ssh" || action != EndedPaneAction.StartAgain)).ToArray()
        };
        view.ShowEnded(last, new EndedPaneBar(shown, action => RunEndedActionAsync(pane, view, session, action)),
            AgentPaneTitle.ShellLabel(session.Shell));
        if (typing) view.FocusTerminal();
        await retired.DisposeAsync();
    }

    private async Task RunEndedActionAsync(Guid pane, WorkspacePaneView view, SessionInfo ended, EndedPaneAction action)
    {
        if (closing || panes.GetValueOrDefault(pane) != view) return;
        Activate(pane);
        await RunAsync(action switch
        {
            EndedPaneAction.ClosePane => ClosePaneAsync,
            EndedPaneAction.NewConversation => StartNewConversationAsync,
            _ => () => StartAgainAsync(pane, ended)
        });
    }

    private async Task StartAgainAsync(Guid pane, SessionInfo ended)
    {
        if (SavedAgent(pane) is not { } saved)
        {
            await StartSavedProfileAsync();
            return;
        }
        var conversation = await AgentRunRecords.ReadLastConversationAsync(ended.Id);
        if (layout.Panes.SingleOrDefault(leaf => leaf.PaneId == pane) is { SessionId: null } target)
            await StartSavedAgentAsync(target, saved, saved.AgentProfileId!.Value,
                conversation is null ? AgentStartMode.PickConversation : AgentStartMode.Resume, conversation);
    }
}
