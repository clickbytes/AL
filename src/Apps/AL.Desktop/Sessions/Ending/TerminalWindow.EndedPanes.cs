using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

// A terminal that ended without the close rule keeps its pane, which becomes what a restored pane without its
// process is: the last screen, a bar and the recovery actions.
internal sealed partial class TerminalWindow
{
    // Every terminal that the host has listed, so that one which goes away is still known.
    private readonly Dictionary<Guid, (SessionInfo Session, Guid Generation)> listed = new();
    // The same end arrives from the reader of the pane and from the list of the host.
    private readonly HashSet<(Guid Pane, Guid Session)> endsSeen = [];

    private void ShowPaneEnd(Guid screen, Guid pane, SessionInfo session, Guid generation, SessionEnd? end,
        TerminalFrame? last)
    {
        if (closing) return;
        endsSeen.Add((pane, session.Id));
        var offer = EndedPaneRule.Decide(session.Shell, EndedName(pane, session), end, hostRestarted: false,
            HasAccount(pane, session));
        // A close that is under way removes the pane itself.
        if (offer is null || !panesClosing.Finished(pane).IsCompleted)
        {
            ScheduleExitedPane(screen, pane, displayedTab == screen);
            return;
        }
        var typing = (panes.GetValueOrDefault(pane)?.Terminal ?? terminal).IsFocused;
        if (KeepEndedPane(screen, pane, session, generation) is not { } view) return;
        navigation.Invalidate();
        OfferEnd(screen, pane, view, session, offer, last);
        if (typing && displayedTab == screen) ActiveTerminal.Focus();
    }

    /// <summary>
    /// For a terminal that ended before its pane could show it. False when the host knows of no end, or when the pane
    /// must not close by itself and the rule would close it.
    /// </summary>
    private async Task<bool> ShowEarlyEndAsync(Guid screen, Guid pane, Guid session, Guid generation,
        bool closesByRule = true)
    {
        if (await controller.ReadEndAsync(session) is not { } end) return false;
        var info = new SessionInfo(session, end.Shell, 0, 0, 0, false, true);
        if (!closesByRule && EndedPaneRule.Decide(info.Shell, EndedName(pane, info), end, false,
            HasAccount(pane, info)) is null) return false;
        ShowPaneEnd(screen, pane, info, generation, end, end.Frame);
        return true;
    }

    // Called before the screens follow the list of the host. A screen that is not read learns of its end only here.
    private void KeepGoneTerminals(IReadOnlyList<SessionInfo> entries, bool connected)
    {
        if (closing || !connected || restoringMainSnapshot || importingScreen) return;
        var generation = controller.Generation;
        foreach (var session in entries) listed[session.Id] = (session, generation);
        var live = entries.Select(session => session.Id).ToHashSet();
        var shown = tabs.Views.SelectMany(tab => ScreenPanes(tab.ViewId)
            .Select(pane => (Screen: tab.ViewId, Pane: pane.Id, pane.Session))).ToArray();
        foreach (var (screen, pane, id) in shown)
        {
            if (id is not Guid session || live.Contains(session) || !listed.TryGetValue(session, out var was) ||
                controller.Current?.Id == session || panes.GetValueOrDefault(pane)?.Controller.Current?.Id == session ||
                !panesClosing.Finished(pane).IsCompleted || !endsSeen.Add((pane, session))) continue;
            KeepGone(screen, pane, was.Session, was.Generation, restarted: was.Generation != generation);
        }
    }

    // The pane is kept at once, and what it says follows when the host has answered.
    private void KeepGone(Guid screen, Guid pane, SessionInfo session, Guid generation, bool restarted)
    {
        if (KeepEndedPane(screen, pane, session, generation) is not { } view) return;
        navigation.Invalidate();
        if (restarted)
        {
            OfferEnd(screen, pane, view, session,
                EndedPaneRule.Decide(session.Shell, EndedName(pane, session), null, hostRestarted: true,
                    HasAccount(pane, session))!, null);
            return;
        }
        _ = UiCommand.RunAsync(AskAsync, "Read how a terminal ended");

        async Task AskAsync()
        {
            var end = await controller.ReadEndAsync(session.Id);
            if (closing || panes.GetValueOrDefault(pane) != view) return;
            if (EndedPaneRule.Decide(session.Shell, EndedName(pane, session), end, false, HasAccount(pane, session))
                is { } offer)
                OfferEnd(screen, pane, view, session, offer, end?.Frame);
            else ScheduleExitedPane(screen, pane, displayedTab == screen);
        }
    }

    private string EndedName(Guid pane, SessionInfo session) =>
        paneNames.GetValueOrDefault(pane) ?? AgentPaneTitle.For(session.Id, session.Shell);

    private bool HasAccount(Guid pane, SessionInfo session) => PaneAgentProfile.For(session.Id,
        AgentSessionProfiles.Shared, restoredPaneBindings.GetValueOrDefault(pane)) is not null;

    // Changes only the state of the window. The caller refreshes it.
    private WorkspacePaneView? KeepEndedPane(Guid screen, Guid pane, SessionInfo session, Guid generation)
    {
        if (!layouts.TryGetValue(screen, out var layout) &&
            !WorkspaceLayout.TryRestore(new WorkspacePane(pane, session.Id), pane, out layout)) return null;
        var next = layout;
        if (layout.Panes.Any(leaf => leaf.PaneId == pane && leaf.SessionId is not null) &&
            !layout.TryUnbind(pane, session.Id, out next)) return null;
        if (!next.Panes.Any(leaf => leaf.PaneId == pane)) return null;

        var old = panes.GetValueOrDefault(pane);
        var saved = restoredPaneBindings.GetValueOrDefault(pane);
        var ssh = sshProfiles.GetValueOrDefault(session.Id);
        var connection = session.Shell == "ssh" ? ssh?.Id ?? saved?.ConnectionProfileId : null;
        var destination = ssh is null || saved?.ConnectionProfileId == ssh.Id && saved.ConnectionDestination is not null
            ? saved?.ConnectionDestination : SshDestinationSummary(ssh);
        var font = old is not null ? old.FontSizeOverride : fontSizes.TryGetValue(pane, out var size) ? size : null;
        var binding = new WorkspacePaneSnapshot(pane, WindowRestorePlanner.NormalizeProfile(session.Shell),
            saved?.WorkingDirectoryId, font,
            generation == Guid.Empty ? saved?.Session : new WorkspaceSessionLink(generation, session.Id),
            paneNames.GetValueOrDefault(pane), connection, destination,
            connection is null ? PaneAgentProfile.For(session.Id, AgentSessionProfiles.Shared, saved) : null);

        var leaf = new WorkspacePane(pane, null);
        var view = new WorkspacePaneView(leaf, ActivateWorkspacePane, committedTheme);
        view.SetFontSize(font ?? settings.TerminalFontSize, font.HasValue);
        ConfigurePaneMenu(leaf, view);
        restoredPaneBindings[pane] = binding;
        view.SetDisplayName(binding.DisplayName);
        view.SetPlaceholder(AgentPaneTitle.ShellLabel(session.Shell), WorkspaceRestoreStatus.Unknown);

        if (old is not null)
        {
            ReplaceRecoveredPane(screen, pane, next, old, view);
            _ = UiCommand.RunAsync(() => old.DisposeAsync().AsTask(), "Release ended pane");
        }
        else
        {
            layouts[screen] = next;
            panes[pane] = view;
            view.Controller.Changed += RefreshActivePane;
            tabs.KeepLayoutWithoutPrimary(screen);
            if (displayedTab == screen) navigation.RestoredScreen = screen;
        }
        MarkMainSnapshotDirty();
        return view;
    }

    private void OfferEnd(Guid screen, Guid pane, WorkspacePaneView view, SessionInfo session, EndedPane offer,
        TerminalFrame? last)
    {
        var binding = restoredPaneBindings[pane];
        view.ShowEnded(last, EndedBar(pane, view, session, offer, binding.ConnectionDestination),
            AgentPaneTitle.ShellLabel(session.Shell));
        AddRecoveryActions(screen, pane, view, binding, ended: true);
        if (offer.Role == EndedPaneRule.LostSshRole)
            Notify("SSH exited with code 255. Reconnect if the connection dropped.", NoticeSeverity.Warning);
    }

    private EndedPaneBar EndedBar(Guid pane, WorkspacePaneView view, SessionInfo? session, EndedPane offer,
        string? destination) => new(offer, async action =>
    {
        // The pane can have moved to another screen since the bar was made.
        var screen = layouts.FirstOrDefault(pair => pair.Value.Panes.Any(leaf => leaf.PaneId == pane)).Key;
        if (closing || screen == Guid.Empty || panes.GetValueOrDefault(pane) != view) return;
        ActivateWorkspacePane(pane);
        switch (action)
        {
            case EndedPaneAction.ClosePane:
                await ClosePaneAsync(screen, pane);
                break;
            case EndedPaneAction.Reconnect:
                await ReconnectPaneAsync(screen, pane, view);
                break;
            case EndedPaneAction.NewConversation:
                if (restoredPaneBindings.GetValueOrDefault(pane) is { } agent)
                    await StartPaneAgentAsync(pane, view, agent, AgentStartMode.New);
                break;
            default:
                if (session is not null) await StartAgainAsync(screen, pane, view, session);
                break;
        }
    }, destination);

    private Task ReconnectPaneAsync(Guid screen, Guid pane, WorkspacePaneView view) =>
        restoredPaneBindings.GetValueOrDefault(pane)?.ConnectionProfileId is not null
            ? ReconnectSavedSshAsync(screen, pane, view) : ChooseSshProfileForPaneAsync(screen, pane, view);

    private async Task StartAgainAsync(Guid screen, Guid pane, WorkspacePaneView view, SessionInfo ended)
    {
        if (restoredPaneBindings.GetValueOrDefault(pane) is not { } binding) return;
        if (ended.Shell == "ssh") await ReconnectPaneAsync(screen, pane, view);
        else if (binding is { ProfileId: "generic", AgentProfileId: not null })
        {
            var conversation = await AgentRunRecords.ReadLastConversationAsync(ended.Id);
            await StartPaneAgentAsync(pane, view, binding,
                conversation is null ? AgentStartMode.PickConversation : AgentStartMode.Resume, conversation);
        }
        else await StartSingleSavedProfileAsync(screen, pane);
    }
}
