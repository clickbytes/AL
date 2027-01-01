using AL.Agents;
using AL.Discovery;
using AL.Session.Contracts;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed class AgentsBindings(TerminalWindow ui)
{
    internal AgentHistoryView agentHistory => ui.parts.Terminals.History.View;
    internal AgentStartButton historyAgent = null!;
    internal AgentStartButton firstHistoryAgent = null!;

    internal AgentHistoryView BuildAgentHistory()
    {
        historyAgent = ui.Landing.BuildAgentStartButton("AgentHistoryStartAgent",
            WorkspaceButtonStyle.CreateOutline("", ui.Accent, ui.Accent));
        firstHistoryAgent = ui.Landing.BuildAgentStartButton("EmptyStartAgent", WorkspaceButtonStyle.CreateOutline("", ui.Text, ui.AppearanceUi.ThemeBorder));
        var view = new AgentHistoryView(ui.Text, ui.Muted, ui.Accent, ui.AppearanceUi.ThemeBorder, ui.AppearanceUi.ThemeBackground,
            ui.AppearanceUi.ThemeWarning, ui.TabBar.agentBrushes, historyAgent.Button, firstHistoryAgent.Button, ui.Services.AgentStates);
        var resume = new AgentHistoryResume(ui.parts.Sessions.Resume, ui.Seen, ui.controller, ui.Notices,
            ui.SessionsUi.ReadAgentProfilesAsync, ui.SessionsUi.ResumeConversationAsync, SessionsUiBindings.RecoveryError);
        ui.Closed += (_, _) => ui.parts.Terminals.History.Dispose();
        return ui.parts.Terminals.History.Bind(view, resume, ui.ScreenUi.SelectAsync, ui.SessionsUi.SetProjectFolderAsync, ui.Notices);
    }
    internal void RefreshHistoryStates() => ui.parts.Terminals.History.RefreshStates();
    internal Task OpenAgentHistoryAsync(Guid? project = null) => ui.parts.Terminals.History.OpenAsync(project);

    private AgentLaunchCoordinator AgentLauncher => field ??= new(ui.controller, ui.Seen, ui.Phases, ui.Programs.Launch, message => ui.statusBar.Activity.Begin(message),
        ui.Notices, ui.parts.Terminals.AgentStart, new(
            pane => (account, create) => ui.SessionsUi.StartAgentInPaneAsync(pane, account, owner => create(owner, (80, 24))),
            CaptureAgentSplit, PaneUiBindings.NoRoomToSplit,
            () => { if (!ui.tools.IsVisible) ui.PaneUi.ActiveTerminal.Focus(); },
            () => { if (!ui.alcPanel.IsVisible && !ui.tools.IsVisible) ui.PaneUi.ActiveTerminal.Focus(); }, ui.Landing.QueueHome));

    private AgentPlace? CaptureAgentSplit(WorkspaceAxis axis) => ui.PaneUi.CaptureSplit(axis) is not { } target ? null :
        async (account, create) =>
            (await ui.PaneUi.SplitAsync(target, PaneStart.Agent(account, ui.Services.SessionProfiles, create), ui.PaneUi.Refuse))?.Controller.Current;

    internal IAgentStartDialogs? StartDialogs { get => AgentLauncher.StartDialogs; set => AgentLauncher.StartDialogs = value; }

    internal Func<IAgentAdapter, CliCandidate?>? StartLookup
    {
        get => AgentLauncher.StartLookup;
        set => AgentLauncher.StartLookup = value;
    }
    internal bool StartingAgent => ui.Programs.discoveringCli;

    internal Task<SessionInfo?> StartAgentAsync(AgentLaunch launch, Guid? paneId = null) =>
        AgentLauncher.StartAgentAsync(launch, paneId);

    internal Task<SessionInfo?> SplitWithAgentAsync(Guid profileId, WorkspaceAxis axis) =>
        AgentLauncher.SplitWithAgentAsync(new AgentLaunch(profileId), axis);
    internal Task<bool> ApproveAgentProgramAsync(string adapterId) => AgentLauncher.ApproveAgentProgramAsync(adapterId);

    private void SayAgent(string message, NoticeSeverity severity) => ui.Notify(message, severity);

    internal AgentAccountActions AccountActions => field ??= new(ui.Services.Accounts, ui.Services.SignIns, AgentLauncher,
        ui.Notices, ui.InputUi.Contributed, () => ui.Options.OpenSettingsTargetAsync(new SettingsTarget("agents")), AddAgentAccountAsync,
        AgentAccountsChanged, adapterId => ui.Options.settingsView?.AgentAccounts.ProgramApproved(adapterId), ui.Seen);

    internal void ConfigureAgentAccounts()
    {
        ui.controller.ProfilesReported = ui.Services.SessionProfiles.Replace;
        ui.Opened += (_, _) => AccountActions.Open();
        ui.Closed += (_, _) => AccountActions.Dispose();
    }

    private void AgentAccountsChanged()
    {
        ui.Landing.ShowAgentStartChoices();
        ui.Refresh();
        ui.TabBar.UpdateScreenTabLabels();
        ui.Options.settingsView?.AgentAccounts.RefreshAccounts();
    }
    internal string AccountTitle(SessionInfo session) => AccountActions.AccountTitle(session);
    internal WorkspaceCommand WithSignInState(WorkspaceCommand command) => AccountActions.WithSignInState(command);

    internal AccountMenu BuildAccountMenu(WorkspaceAxis? axis = null, Func<bool>? select = null) =>
        AccountActions.BuildAccountMenu(axis, select);

    internal async Task AddAgentAccountAsync()
    {
        await ui.Options.OpenSettingsTargetAsync(new SettingsTarget("agents"));
        if (ui.tools.Current == "Settings") ui.Options.settingsView?.AgentAccounts.NewAccount();
    }

    internal WaitingAgentButton WaitingAgents => field ??= new(TerminalWindow.ActionButton("", WorkspaceButtonVariant.Ghost),
        ui.Services.AgentStates, () => ui.InputUi.bindings.Text(WorkspaceActionIds.AgentNextWaiting), () => ui.PaneUi.ActiveController.Current?.Id,
        () => ui.InputUi.CommandsAvailable, ui.Seen, ui.Notices, session => ui.ScreenUi.SelectAsync(session));
    internal Button BuildWaitingAgents() => WaitingAgents.Build(ui.TabBar.agentBrushes);
    internal WorkspaceCommand NextWaitingAgentCommand() => WaitingAgents.Command();
}
