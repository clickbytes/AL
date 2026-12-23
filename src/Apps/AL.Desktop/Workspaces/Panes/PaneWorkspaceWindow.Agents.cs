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

    private IAgentStartDialogs CreateAgentDialogs() => new AgentStartDialogs(
        new CliLaunchDialogs(this, () => theme,
            () => new(Brush.Parse(theme.Surface), Brush.Parse(theme.Text), Brush.Parse(theme.Muted),
                Brush.Parse(theme.Accent)),
            label => WorkspaceButtonStyle.CreateThemed(label, WorkspaceButtonVariant.Secondary, theme)),
        message => status.Text = message);

    private Task StartSavedAgentAsync(WorkspacePane target, WorkspacePaneSnapshot saved, Guid account)
    {
        if (!directory.Connected)
        {
            status.Text = "Connect to the session host first.";
            return Task.CompletedTask;
        }
        var start = new PaneAgentStart(new RestoredAgentPane(this, target.PaneId, panes[target.PaneId], saved));
        var workspace = Workspace.Id;
        return start.RunAsync(account, agentStarts,
            window => new AgentStartSteps(window, AgentDialogs ?? CreateAgentDialogs(), domain, AgentLookup),
            id => SavedProfileLauncher.AccountRefusalAsync(id),
            () => Task.Run<string?>(() => SessionRecoveryProfile.Read(workspace).Folder));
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

        public void Say(string message) => window.status.Text = message;
        public Task<bool> SupportsAgentsAsync() => window.directory.SupportsAgentsAsync();

        public Task<IReadOnlyList<SessionProfile>?> ReadSessionProfilesAsync() =>
            window.directory.TryReadSessionProfilesAsync();

        public Task<SessionInfo?> CreateAsync(Guid account, Guid generation, Func<bool> current,
            Func<SessionController, Task<SessionInfo?>> create, Action<string> refused) =>
            PaneAgentLauncher.StartAsync(account, generation, current, create, refused);

        public async Task<bool> ShowAsync(Guid session, Guid generation)
        {
            if (await window.ShowInPaneAsync(paneId, session) is not { } shown) return false;
            await shown.Controller.ClaimIfFreeAsync();
            return !window.closing && window.panes.GetValueOrDefault(paneId) == shown &&
                shown.Controller.Generation == generation &&
                shown.Controller.Current is { Exited: false } live && live.Id == session;
        }
    }
}
