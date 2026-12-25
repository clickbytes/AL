using AL.Agents;
using AL.Discovery;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Media;

namespace AL.Desktop;

// Starts the agent of a restored pane, only when the user asks.
internal sealed partial class PaneWorkspaceWindow
{
    private readonly AgentStartFlow agentStarts = new();

    /// <summary>Replaced by the host probe, which answers the questions of a start itself.</summary>
    internal IAgentStartDialogs? AgentDialogs { get; set; }
    /// <summary>Replaced by the host probe, so that it never finds a real tool.</summary>
    internal Func<IAgentAdapter, CliCandidate?>? AgentLookup { get; set; }

    private ShellStarter? shellStarter;
    private ShellStarter Shells => shellStarter ??= new(CustomShellStart.For(CreateCliDialogs));

    private CliLaunchDialogs CreateCliDialogs() => new(this, () => theme,
        () => new(Brush.Parse(theme.Surface), Brush.Parse(theme.Text), Brush.Parse(theme.Muted),
            Brush.Parse(theme.Accent)),
        (label, variant) => WorkspaceButtonStyle.CreateThemed(label, variant, theme));

    private IAgentStartDialogs CreateAgentDialogs() => new AgentStartDialogs(CreateCliDialogs(),
        message => Notify(message, NoticeSeverity.Warning));

    private Task StartNewConversationAsync()
    {
        var target = layout.Panes.Single(pane => pane.PaneId == layout.ActivePaneId);
        if (target.SessionId is null && SavedAgent(target.PaneId) is { } saved)
            return StartSavedAgentAsync(target, saved, saved.AgentProfileId!.Value, AgentStartMode.New);
        Notify("Select an empty restored pane that ran an agent first.", NoticeSeverity.Warning);
        return Task.CompletedTask;
    }

    private WorkspacePaneSnapshot? SavedAgent(Guid paneId) =>
        savedPanes.GetValueOrDefault(paneId) is { ProfileId: "generic", AgentProfileId: not null } saved ? saved : null;

    private Task StartSavedAgentAsync(WorkspacePane target, WorkspacePaneSnapshot saved, Guid account,
        AgentStartMode mode = AgentStartMode.PickConversation, string? conversation = null)
    {
        if (!directory.Connected)
        {
            Notify("Connect to the session host first.", NoticeSeverity.Warning);
            return Task.CompletedTask;
        }
        var start = new PaneAgentStart(new RestoredAgentPane(this, target.PaneId, panes[target.PaneId], saved));
        var workspace = Workspace.Id;
        return start.RunAsync(account, mode, agentStarts,
            window => new AgentStartSteps(window, AgentDialogs ?? CreateAgentDialogs(), domain, AgentLookup),
            id => SavedProfileLauncher.AccountRefusalAsync(id),
            () => Task.Run<string?>(() => SessionRecoveryProfile.Read(workspace).Folder), conversation);
    }

    private sealed class RestoredAgentPane(PaneWorkspaceWindow window, Guid paneId, WorkspacePaneView view,
        WorkspacePaneSnapshot saved) : IRestoredAgentPane
    {
        public bool Closing => window.closing;
        public bool Connected => window.directory.Connected;
        public Guid Generation => window.directory.Generation;

        public bool Empty => window.panes.GetValueOrDefault(paneId) == view &&
            window.savedPanes.GetValueOrDefault(paneId) == saved &&
            window.layout.Panes.Any(leaf => leaf.PaneId == paneId && leaf.SessionId is null);

        public void Say(string message, NoticeSeverity severity) => window.Notify(message, severity);
        public Task<string?> ProposedFolderAsync() => ProjectFolders.ProposedForAsync(window.Workspace.Id);
        public Task StartedAsync(Guid run) => AgentRunRecords.AssignAsync(run, window.Workspace.Id);

        public Task<IReadOnlyList<SessionProfile>?> ReadSessionProfilesAsync() =>
            window.directory.TryReadSessionProfilesAsync();

        public Task<SessionInfo?> CreateAsync(Guid account, Guid generation, Func<bool> current,
            Func<SessionController, Task<SessionInfo?>> create, Action<string> refused) =>
            PaneAgentLauncher.StartAsync(account, generation, current, create, refused, window.ReportFromTerminal);

        public async Task<PaneAgentView> ShowAsync(Guid session, Guid generation)
        {
            if (await window.ShowInPaneAsync(paneId, session) is not { } shown) return PaneAgentView.Hidden;
            if (await window.ShowEarlyEndAsync(paneId, session, generation)) return PaneAgentView.Ended;
            await shown.Controller.ClaimIfFreeAsync();
            if (window.closing || window.panes.GetValueOrDefault(paneId) != shown) return PaneAgentView.Hidden;
            if (shown.Controller.Current is { Exited: false } live)
                return live.Id == session && shown.Controller.Generation == generation
                    ? PaneAgentView.Shown : PaneAgentView.Hidden;
            return await window.ShowEarlyEndAsync(paneId, session, generation) ? PaneAgentView.Ended : PaneAgentView.Hidden;
        }
    }
}
