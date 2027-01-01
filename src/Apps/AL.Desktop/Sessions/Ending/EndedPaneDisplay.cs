using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Replaces a stopped terminal with its last screen and recovery actions, without starting a process.</summary>
internal sealed class EndedPaneDisplay(IPanes panes, PaneIdentities identities, AgentPaneTitle titles,
    AgentSessionProfiles profiles, ILayoutSaver saver, INotices notices, EndedPaneActions actions,
    Func<WorkspacePane, int?, Pane> create, Action<Guid, Guid, WorkspaceLayout, Pane, Pane> replace,
    Action<Guid, Guid, Pane, WorkspacePaneSnapshot> addRecovery)
{
    internal string Name(Guid pane, SessionInfo session) =>
        EndedPaneBinding.Name(identities.Names.GetValueOrDefault(pane), session, titles);

    internal bool HasAccount(Guid pane, SessionInfo session) => PaneAgentProfile.For(session.Id,
        profiles, identities.Saved.GetValueOrDefault(pane)) is not null;

    // Changes only the state of the window. The caller refreshes it.
    internal Pane? Keep(Guid screen, Guid pane, SessionInfo session, Guid generation)
    {
        if (!panes.Layouts.TryGetValue(screen, out var layout) || panes.Views.GetValueOrDefault(pane) is not { } old ||
            Unbind(layout, pane, session.Id) is not { } next) return null;
        var saved = identities.Saved.GetValueOrDefault(pane);
        var font = old.FontSizeOverride;
        var binding = EndedPaneBinding.Keep(pane, session, generation, saved, font, identities.Names.GetValueOrDefault(pane),
            identities.Connections.GetValueOrDefault(session.Id), profiles);

        var view = create(new(pane, null), font);
        identities.Saved[pane] = binding;
        view.SetDisplayName(binding.DisplayName);
        view.SetPlaceholder(AgentPaneTitle.ShellLabel(session.Shell), WorkspaceRestoreStatus.Unknown);

        replace(screen, pane, next, old, view);
        _ = UiCommand.RunAsync(() => old.DisposeAsync().AsTask(), "Release ended pane");
        saver.Changed();
        return view;
    }

    internal void Offer(Guid screen, Guid pane, Pane view, SessionInfo session, EndedPane offer,
        TerminalFrame? last)
    {
        var binding = identities.Saved[pane];
        view.ShowEnded(last, actions.Bar(pane, view, session, offer, binding.ConnectionDestination),
            AgentPaneTitle.ShellLabel(session.Shell));
        addRecovery(screen, pane, view, binding);
        if (offer.Role == EndedPaneRule.LostSshRole)
            notices.Post("SSH exited with code 255. Reconnect if the connection dropped.", NoticeSeverity.Warning);
    }

    // An early end can arrive before binding. An end of a former session cannot replace the new one.
    internal static WorkspaceLayout? Unbind(WorkspaceLayout layout, Guid pane, Guid session)
    {
        var leaf = layout.Panes.FirstOrDefault(item => item.PaneId == pane);
        if (leaf is null) return null;
        if (leaf.SessionId is null) return layout;
        return layout.TryUnbind(pane, session, out var next) ? next : null;
    }
}
