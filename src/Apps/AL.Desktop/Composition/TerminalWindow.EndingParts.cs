using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    /// <summary>Desktop checks can simulate closing the last window.</summary>
    internal Func<bool>? ClosesAsLastWindow { get; set; }

    private TerminalOwners TerminalOwners => field ??= new(this, Workspace.Id, () => OpenTerminalWindows());

    private BackgroundSessions BackgroundSessions => field ??= SessionParts.CreateBackground(Context, TerminalOwners, () =>
    {
        RefreshStatusBar();
        Refresh();
    });

    private Task<bool> ConfirmRunningTerminalsAsync(CancellationToken systemShutsDown) =>
        parts.Sessions.Closing.ConfirmAsync(this, ClosesAsLastWindow, () => FrameMembers,
            () => (closesFrame ? FrameMembers : [this]).Select(window => window.files.Copies), systemShutsDown);

    private HashSet<Guid> OpenSessions() => TerminalOwners.OpenSessions();
    private int TerminalsInBackground() => BackgroundSessions.Count();
    private void BackgroundTerminalsChanged() => BackgroundSessions.Changed();
    private Task EndBackgroundTerminalsAsync() => BackgroundSessions.EndAsync(MayStartClose, value => closingPanes = value);

    private EndedPaneActions EndActions => field ??= new(Context.Windows.Own, Context.Identities, ClosePaneAsync,
        (screen, pane, view) => ReconnectSavedSshAsync(screen, pane, view), ChooseSshProfileForPaneAsync,
        StartPaneAgentAsync, StartSingleSavedProfileAsync);

    private EndedPanes Ended => field ??= SessionParts.CreateEnded(Context, panesClosing, ScheduleExitedPane, EndActions,
        CreateEndedPane, ReplaceRecoveredPane, (screen, pane, view, binding) =>
            AddRecoveryActions(screen, pane, view, binding, ended: true));

    private Pane CreateEndedPane(WorkspacePane leaf, int? font)
    {
        var view = new Pane(leaf, ActivateWorkspacePane, committedTheme, InputScopes, PaneAgents.Of(Services));
        view.SetFontSize(font ?? settings.TerminalFontSize, font.HasValue);
        ConfigurePaneMenu(leaf, view);
        return view;
    }

    private void ShowPaneEnd(Guid screen, Guid pane, SessionInfo session, Guid generation, SessionEnd? end,
        TerminalFrame? last) => Ended.ShowPaneEnd(screen, pane, session, generation, end, last);

    private Task<bool> ShowEarlyEndAsync(Guid screen, Guid pane, Guid session, Guid generation,
        bool closesByRule = true) => Ended.ShowEarlyEndAsync(screen, pane, session, generation, closesByRule);

    private void KeepGoneTerminals(IReadOnlyList<SessionInfo> entries, bool connected) =>
        Ended.KeepGoneTerminals(entries, connected);

    private EndedPaneBar EndedBar(Guid pane, Pane view, SessionInfo? session, EndedPane offer,
        string? destination) => EndActions.Bar(pane, view, session, offer, destination);
}
