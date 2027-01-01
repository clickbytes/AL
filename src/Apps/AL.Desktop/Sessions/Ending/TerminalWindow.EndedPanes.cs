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
        var typing = panes.GetValueOrDefault(pane)?.Terminal.IsFocused == true;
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

    // A screen that is not read learns of the end of its terminal only from the host's list.
    private void KeepGoneTerminals(IReadOnlyList<SessionInfo> entries, bool connected)
    {
        if (closing || !connected) return;
        var generation = controller.Generation;
        foreach (var session in entries) listed[session.Id] = (session, generation);
        // A restore or an import has not bound its panes yet. The refresh that follows it keeps those that are gone
        // by then.
        if (!Phases.MayDropGoneTerminals) return;
        var live = entries.Select(session => session.Id).ToHashSet();
        var shown = tabs.Views.SelectMany(tab => ScreenPanes(tab.ViewId)
            .Select(pane => (Screen: tab.ViewId, Pane: pane.Id, pane.Session))).ToArray();
        foreach (var (screen, pane, id) in shown)
        {
            if (id is not Guid session || live.Contains(session) || !listed.TryGetValue(session, out var was) ||
                panes.GetValueOrDefault(pane)?.Controller.Current?.Id == session ||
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
        EndedPaneBinding.Name(paneNames.GetValueOrDefault(pane), session, Services.Titles);

    private bool HasAccount(Guid pane, SessionInfo session) => PaneAgentProfile.For(session.Id,
        Services.SessionProfiles, restoredPaneBindings.GetValueOrDefault(pane)) is not null;

    // Changes only the state of the window. The caller refreshes it.
    private Pane? KeepEndedPane(Guid screen, Guid pane, SessionInfo session, Guid generation)
    {
        if (!layouts.TryGetValue(screen, out var layout) || panes.GetValueOrDefault(pane) is not { } old) return null;
        var next = layout;
        if (layout.Panes.Any(leaf => leaf.PaneId == pane && leaf.SessionId is not null) &&
            !layout.TryUnbind(pane, session.Id, out next)) return null;
        if (!next.Panes.Any(leaf => leaf.PaneId == pane)) return null;

        var saved = restoredPaneBindings.GetValueOrDefault(pane);
        var font = old.FontSizeOverride;
        var binding = EndedPaneBinding.Keep(pane, session, generation, saved, font, paneNames.GetValueOrDefault(pane),
            sshProfiles.GetValueOrDefault(session.Id), Services.SessionProfiles);

        var leaf = new WorkspacePane(pane, null);
        var view = new Pane(leaf, ActivateWorkspacePane, committedTheme, InputScopes, PaneAgents.Of(Services));
        view.SetFontSize(font ?? settings.TerminalFontSize, font.HasValue);
        ConfigurePaneMenu(leaf, view);
        restoredPaneBindings[pane] = binding;
        view.SetDisplayName(binding.DisplayName);
        view.SetPlaceholder(AgentPaneTitle.ShellLabel(session.Shell), WorkspaceRestoreStatus.Unknown);

        ReplaceRecoveredPane(screen, pane, next, old, view);
        _ = UiCommand.RunAsync(() => old.DisposeAsync().AsTask(), "Release ended pane");
        MarkMainSnapshotDirty();
        return view;
    }

    private void OfferEnd(Guid screen, Guid pane, Pane view, SessionInfo session, EndedPane offer,
        TerminalFrame? last)
    {
        var binding = restoredPaneBindings[pane];
        view.ShowEnded(last, EndedBar(pane, view, session, offer, binding.ConnectionDestination),
            AgentPaneTitle.ShellLabel(session.Shell));
        AddRecoveryActions(screen, pane, view, binding, ended: true);
        if (offer.Role == EndedPaneRule.LostSshRole)
            Notify("SSH exited with code 255. Reconnect if the connection dropped.", NoticeSeverity.Warning);
    }

    private EndedPaneBar EndedBar(Guid pane, Pane view, SessionInfo? session, EndedPane offer,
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

    private Task ReconnectPaneAsync(Guid screen, Guid pane, Pane view) =>
        restoredPaneBindings.GetValueOrDefault(pane)?.ConnectionProfileId is not null
            ? ReconnectSavedSshAsync(screen, pane, view) : ChooseSshProfileForPaneAsync(screen, pane, view);

    private async Task StartAgainAsync(Guid screen, Guid pane, Pane view, SessionInfo ended)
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
