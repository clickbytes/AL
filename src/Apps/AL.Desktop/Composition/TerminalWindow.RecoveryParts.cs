using AL.Agents;
using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private RecoveryParts Recovery => parts.Sessions.Recovery;
    private SessionRecoveryCommands RecoveryCommands => field ??= new(CatalogWindows, CatalogOpening,
        () => OpenTerminalWindows().OfType<TerminalWindow>().Select(window => window.Seen));

    private RecoveryParts CreateRecovery()
    {
        var placement = new RecoveryPlacement(paneState, screenViews, RefreshActivePane, ShowPaneLayout,
            (leaf, generation) => new(leaf, ActivateWorkspacePane, committedTheme, InputScopes, PaneAgents.Of(Services))
            {
                ExpectedGeneration = generation
            }, PreparePane, ConfigurePaneMenu);
        var ssh = new RecoverySsh(Context.Panes, identities, Context.Life, Dialogs, Notices, Context.Layout,
            ActionButton, IsConnectionCatalogFailure, SshDestinationSummary, ReconnectSshPaneAsync);
        return new(Context, parts.Sessions.Resume, Launch, placement, Ended, EndActions, ssh,
            new(Seen, ArchiveTerminalAsync, ViewArchiveAsync, DeleteArchiveAsync), ActionButton, () => StorageProvider,
            StartAgentAsync, ReportFromTerminal, NewPaneController, OpenSessionRecoveryAsync);
    }

    internal async Task OpenSessionRecoveryAsync()
    {
        if (!closing && await tools.OpenAsync("Sessions")) await catalogView.ShowRecoveryAsync(Workspace.Id);
    }

    private StartBlocker RecoveryBlocker(WorkspacePaneSnapshot saved) => ScreenProfileRecovery.Blocker(saved, OfferedShells);

    private const string RecoverScreenCommand = ScreenRecovery.RecoverScreenCommand;
    private bool CanRecoverScreen(Guid screen) => Recovery.Screen.CanRecoverScreen(screen);
    private Task RecoverScreenAsync(Guid screen) => Recovery.Screen.RecoverScreenAsync(screen);
    internal Task EditRecoverySettingsAsync() => Recovery.Editor.EditRecoverySettingsAsync();
    internal Task ReviewSavedToolAsync() => Recovery.Tools.ReviewSavedToolAsync();
    private static bool RecoveryError(Exception error) => RecoveryProfiles.RecoveryError(error);
    private Task<SessionRecoveryProfile?> ReadRecoveryProfileAsync() => Recovery.Profiles.ReadRecoveryProfileAsync();
    private Task<IReadOnlyList<AgentProfile>?> ReadAgentProfilesAsync() => Recovery.Profiles.ReadAgentProfilesAsync();
    private Task<(Guid ProfileId, bool Save)?> ChooseRecoveryAccountAsync(string tool, IReadOnlyList<AgentProfile> profiles) =>
        Recovery.Prompts.ChooseRecoveryAccountAsync(tool, profiles);
    private Task<OpenConversationAction> AskAboutOpenConversationAsync(bool shown) =>
        Recovery.Prompts.AskAboutOpenConversationAsync(shown);
    private Task<string> StartSessionTerminalsAsync(Guid id) => RecoveryCommands.StartSessionTerminalsAsync(id);
    private Task GoToSessionAsync(Guid session) => Context.Windows.TryGoToSessionAsync(session);
    private Task ResumeConversationAsync(AgentLaunch launch, Func<bool> current) =>
        Recovery.Agents.ResumeConversationAsync(launch, current);
    private Task StartPaneAgentAsync(Guid id, Pane view, WorkspacePaneSnapshot binding, AgentStartMode start,
        string? conversation = null) => Recovery.Agents.StartPaneAgentAsync(id, view, binding, start, conversation);

    private Task<SessionInfo?> StartAgentInPaneAsync(Guid paneId, Guid account,
        Func<SessionController, Task<SessionInfo?>> create) => Recovery.Starts.StartAgentInPaneAsync(paneId, account, create);
    private Task<WorkspaceLayout?> StartRestoredMainProfileAsync(Guid tabId, Guid paneId, string folder) =>
        Recovery.Starts.StartRestoredMainProfileAsync(tabId, paneId, folder: folder);
    private Task StartSingleSavedProfileAsync(Guid tab, Guid pane) => Recovery.Screen.StartSingleSavedProfileAsync(tab, pane);
    private Task ChooseSshProfileForPaneAsync(Guid tab, Guid id, Pane view) =>
        Recovery.Ssh.ChooseSshProfileForPaneAsync(tab, id, view);
    private Task ReconnectSavedSshAsync(Guid tab, Guid id, Pane view) => Recovery.Ssh.ReconnectSavedSshAsync(tab, id, view);

    private void AddRecoveryActions(Guid tab, Guid id, Pane view, WorkspacePaneSnapshot binding, bool ended = false) =>
        Recovery.Menu.AddRecoveryActions(tab, id, view, binding, ended);
    private Task RecoverUnavailablePaneAsync(Guid tab, Guid id, Guid session, PendingRestoredPane pending) =>
        Recovery.Unavailable.RecoverUnavailablePaneAsync(tab, id, session, pending);
    private void ReplaceRecoveredPane(Guid tab, Guid id, WorkspaceLayout next, Pane old, Pane view) =>
        Recovery.Placement.Replace(tab, id, next, old, view);
}
