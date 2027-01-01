using AL.Agents;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia;

namespace AL.Desktop;

internal sealed class SessionsUiBindings(TerminalWindow ui)
{
    internal WorkspaceCatalogView catalogView = null!;
    internal readonly SessionOperation sessionOperation = new();

    internal bool openingWorkspace
    {
        get => sessionOperation.Opening;
        set => sessionOperation.Opening = value;
    }

    internal CatalogWindows CatalogWindows => field ??= new(ui.Context.Windows, () =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Windows
            .OfType<TerminalWindow>().Select(window => window.Seen) ?? []);

    private CatalogEntries CatalogEntries => field ??= new(CatalogWindows, ui.Context.Life, ui.Dialogs, ui.tools,
        ui.Landing.ReadHomeInventoryAsync, id => ui.OpenTerminalWindows().OfType<IWorkspaceWindow>().Any(w => w.Workspace.Id == id),
        ui.TabBar.RenameOpenSession, TerminalWindow.IsMainSnapshotFailure);

    private CatalogOpening CatalogOpening => field ??= new(CatalogWindows, sessionOperation, ui.Context.Life, ui.Context.Activity,
        ui.tools, new RestoreWindows(ui), () => ui.firstScreenPending, () => ui.ShownInFrame.CloseReplacedInFrame(),
        TerminalWindow.IsMainSnapshotFailure);

    private CatalogCreation CatalogCreation => field ??= new(CatalogWindows, sessionOperation, ui.Context.NewWindows,
        ui.Context.Life, ui.Dialogs, ui.Context.Activity, ui.Notices, ui.tools, Projects.Updates, id => catalogView.RefreshAsync(id),
        () => ui.ShownInFrame.CloseReplacedInFrame(), TerminalWindow.IsMainSnapshotFailure);

    internal WorkspaceCatalogView BuildSessionCatalog()
    {
        ui.parts.Sessions.BindRecovery(CreateRecovery);
        ui.parts.Sessions.Snapshots = new(() => ui.Saving.CaptureMainWindow(), ui.Saving.SaveMainSnapshotAsync, ui.Saving.RestoreMainLayoutAsync,
            () => ui.PaneUi.ActiveTerminal.Focus());
        return catalogView = new WorkspaceCatalogView(ui.Workspace.Id,
            ReadLiveSessionsAsync, NewSessionAsync, OpenCatalogEntryAsync, RenameSavedSessionAsync,
            DeleteSavedSessionAsync,
            new SessionLayoutActions(CatalogEntries.SaveSessionLayoutAsync, CatalogOpening.RestoreSessionLayoutAsync,
                ui.Saving.PlanMainRestore, CatalogEntries.DeleteSavedLayoutAsync),
            new SessionRecoveryActions(RecoveryBlocker, StartSessionTerminalsAsync,
                RecoveryCommands.RunRecoveryExtraAsync),
            ui.Text, ui.Muted, ui.Accent, ui.AppearanceUi.ThemeBorder, ui.AppearanceUi.ThemeBackground, ui.Services.Titles);
    }

    internal async Task OpenSessionCatalogAsync()
    {
        if (!ui.closing) await ui.tools.OpenAsync("Sessions");
    }

    internal async Task OpenSessionLayoutsAsync()
    {
        if (!ui.closing && await ui.tools.OpenAsync("Sessions")) await catalogView.ShowLayoutsAsync(ui.Workspace.Id);
    }
    internal Task<string> RenameSavedSessionAsync(Guid id, string name) => CatalogEntries.RenameSavedSessionAsync(id, name);

    internal Task<string> DeleteSavedSessionAsync(Guid id) => CatalogEntries.DeleteSavedSessionAsync(id);
    internal Task<LiveSessions> ReadLiveSessionsAsync() => CatalogEntries.ReadLiveSessionsAsync();
    internal Task NewSessionAsync() => NewSessionAsync(null);
    internal Task NewSessionAsync(Guid? project) => CreateSessionAsync(project, null);

    internal Task CreateSessionAsync(Guid? project, string? firstFolder, Func<bool>? stillCurrent = null) =>
        CatalogCreation.CreateSessionAsync(project, firstFolder, stillCurrent);
    internal Task<string> OpenCatalogEntryAsync(Guid id) => CatalogOpening.OpenCatalogEntryAsync(id);

    internal Task<string> OpenCatalogEntryAsync(Guid id, Func<bool> canceled) =>
        CatalogOpening.OpenCatalogEntryAsync(id, canceled);
    internal TerminalWindow? FindOpenWorkspace(Guid id) => (CatalogWindows.Find(id) as WindowEndpoints)?.Window;
    internal void FocusWorkspace() => CatalogWindows.Focus(ui.Seen);

    private sealed class RestoreWindows(TerminalWindow neighbour) : IRestoreWindows
    {
        public async Task<IReadOnlyList<IOpenWindow>> OpenAsync(WorkspaceContext context,
            WorkspaceRestoreSelection selection, IReadOnlyList<WorkspacePaneRestore> plans, Func<bool> canceled,
            bool resume = false, bool ownPlace = false) =>
            (await WorkspaceRestoreCoordinator.OpenAsync(context, selection, plans, canceled, resume, neighbour, ownPlace))
                .Select(window => window.Seen).ToArray();
    }

    private ProjectParts Projects => field ??= new(ui.Context, ui.Monitoring.RefreshProjectCpuPolicy,
        () => ui.Options.PreferenceWindows().Append(ui).Distinct().Select(window => window.SessionsUi.Projects.Membership),
        TerminalWindow.IsMainSnapshotFailure, id => ui.Agents.OpenAgentHistoryAsync(id), id => NewSessionAsync(id));
    internal WorkspaceProjectCatalog? projectCatalog => Projects.Membership.Catalog;
    internal IReadOnlyDictionary<Guid, string> projectFolders => Projects.Membership.Folders;
    internal WorkspaceProject? ProjectFor(Guid session) => Projects.Membership.ProjectFor(session);

    internal IReadOnlyList<OverviewNode> GroupExplorerProjects(IReadOnlyList<OverviewNode> items) =>
        Projects.Membership.GroupExplorerProjects(items);
    internal Task RefreshProjectsAsync() => Projects.Updates.RefreshProjectsAsync();
    internal Task NewProjectAsync() => Projects.Actions.NewProjectAsync();
    internal Task RenameProjectAsync(Guid id) => Projects.Actions.RenameProjectAsync(id);
    internal Task EditProjectCpuAsync(Guid id) => Projects.Actions.EditProjectCpuAsync(id);
    internal Task MoveSessionToProjectAsync() => Projects.Actions.MoveSessionToProjectAsync();
    internal Task RemoveSessionFromProjectAsync() => Projects.Actions.RemoveSessionFromProjectAsync();
    internal Task DeleteProjectAsync(Guid id) => Projects.Actions.DeleteProjectAsync(id);
    internal Task SetProjectFolderAsync(Guid id) => Projects.Folders.SetProjectFolderAsync(id);
    internal Task ChangeProjectFolderAsync(Guid id, string? folder) => Projects.Folders.ChangeProjectFolderAsync(id, folder);

    internal IEnumerable<WorkspaceCommand> ProjectCommands() => Projects.Palette.Commands();
    private RecoveryParts Recovery => ui.parts.Sessions.Recovery;

    private SessionRecoveryCommands RecoveryCommands => field ??= new(CatalogWindows, CatalogOpening,
        () => ui.OpenTerminalWindows().OfType<TerminalWindow>().Select(window => window.Seen));

    private RecoveryParts CreateRecovery()
    {
        var placement = new RecoveryPlacement(ui.paneState, ui.ScreenUi.screenViews, ui.PaneUi.RefreshActivePane, ui.ScreenUi.ShowPaneLayout,
            (leaf, generation) => new(leaf, ui.PaneUi.ActivateWorkspacePane, ui.AppearanceUi.committedTheme, ui.InputScopes, PaneAgents.Of(ui.Services))
            {
                ExpectedGeneration = generation
            }, ui.PaneUi.PreparePane, ui.PaneUi.ConfigurePaneMenu);
        var ssh = new RecoverySsh(ui.Context.Panes, ui.PaneUi.identities, ui.Context.Life, ui.Dialogs, ui.Notices, ui.Context.Layout,
            TerminalWindow.ActionButton, ProgramsBindings.IsConnectionCatalogFailure, TerminalWindow.SshDestinationSummary, ui.Programs.ReconnectSshPaneAsync);
        return new(ui.Context, ui.parts.Sessions.Resume, ui.Programs.Launch, placement, ui.Explorer.Ended, ui.Explorer.EndActions, ssh,
            new(ui.Seen, ui.AppearanceUi.ArchiveTerminalAsync, ui.AppearanceUi.ViewArchiveAsync, ui.AppearanceUi.DeleteArchiveAsync), TerminalWindow.ActionButton, () => ui.StorageProvider,
            ui.Agents.StartAgentAsync, ui.ReportFromTerminal, ui.PaneUi.NewPaneController, OpenSessionRecoveryAsync);
    }

    internal async Task OpenSessionRecoveryAsync()
    {
        if (!ui.closing && await ui.tools.OpenAsync("Sessions")) await catalogView.ShowRecoveryAsync(ui.Workspace.Id);
    }
    private StartBlocker RecoveryBlocker(WorkspacePaneSnapshot saved) => ScreenProfileRecovery.Blocker(saved, ui.Programs.OfferedShells);

    internal const string RecoverScreenCommand = ScreenRecovery.RecoverScreenCommand;
    internal bool CanRecoverScreen(Guid screen) => Recovery.Screen.CanRecoverScreen(screen);
    internal Task RecoverScreenAsync(Guid screen) => Recovery.Screen.RecoverScreenAsync(screen);
    internal Task EditRecoverySettingsAsync() => Recovery.Editor.EditRecoverySettingsAsync();
    internal Task ReviewSavedToolAsync() => Recovery.Tools.ReviewSavedToolAsync();
    internal static bool RecoveryError(Exception error) => RecoveryProfiles.RecoveryError(error);
    internal Task<SessionRecoveryProfile?> ReadRecoveryProfileAsync() => Recovery.Profiles.ReadRecoveryProfileAsync();
    internal Task<IReadOnlyList<AgentProfile>?> ReadAgentProfilesAsync() => Recovery.Profiles.ReadAgentProfilesAsync();

    internal Task<(Guid ProfileId, bool Save)?> ChooseRecoveryAccountAsync(string tool, IReadOnlyList<AgentProfile> profiles) =>
        Recovery.Prompts.ChooseRecoveryAccountAsync(tool, profiles);

    internal Task<OpenConversationAction> AskAboutOpenConversationAsync(bool shown) =>
        Recovery.Prompts.AskAboutOpenConversationAsync(shown);
    internal Task<string> StartSessionTerminalsAsync(Guid id) => RecoveryCommands.StartSessionTerminalsAsync(id);
    internal Task GoToSessionAsync(Guid session) => ui.Context.Windows.TryGoToSessionAsync(session);

    internal Task ResumeConversationAsync(AgentLaunch launch, Func<bool> current) =>
        Recovery.Agents.ResumeConversationAsync(launch, current);

    internal Task StartPaneAgentAsync(Guid id, Pane view, WorkspacePaneSnapshot binding, AgentStartMode start,
        string? conversation = null) => Recovery.Agents.StartPaneAgentAsync(id, view, binding, start, conversation);

    internal Task<SessionInfo?> StartAgentInPaneAsync(Guid paneId, Guid account,
        Func<SessionController, Task<SessionInfo?>> create) => Recovery.Starts.StartAgentInPaneAsync(paneId, account, create);

    internal Task<WorkspaceLayout?> StartRestoredMainProfileAsync(Guid tabId, Guid paneId, string folder) =>
        Recovery.Starts.StartRestoredMainProfileAsync(tabId, paneId, folder: folder);
    internal Task StartSingleSavedProfileAsync(Guid tab, Guid pane) => Recovery.Screen.StartSingleSavedProfileAsync(tab, pane);

    internal Task ChooseSshProfileForPaneAsync(Guid tab, Guid id, Pane view) =>
        Recovery.Ssh.ChooseSshProfileForPaneAsync(tab, id, view);
    internal Task ReconnectSavedSshAsync(Guid tab, Guid id, Pane view) => Recovery.Ssh.ReconnectSavedSshAsync(tab, id, view);

    internal void AddRecoveryActions(Guid tab, Guid id, Pane view, WorkspacePaneSnapshot binding, bool ended = false) =>
        Recovery.Menu.AddRecoveryActions(tab, id, view, binding, ended);

    internal Task RecoverUnavailablePaneAsync(Guid tab, Guid id, Guid session, PendingRestoredPane pending) =>
        Recovery.Unavailable.RecoverUnavailablePaneAsync(tab, id, session, pending);

    internal void ReplaceRecoveredPane(Guid tab, Guid id, WorkspaceLayout next, Pane old, Pane view) =>
        Recovery.Placement.Replace(tab, id, next, old, view);
}
