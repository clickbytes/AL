using AL.Agents;
using AL.Discovery;
using AL.Session.Contracts;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed partial class TerminalWindow : IAgentWindow
{
    private AgentLaunchCoordinator AgentLauncher => field ??= new(controller, Seen, Phases, Launch, message => statusBar.Activity.Begin(message),
        Notices, parts.Terminals.AgentStart, new(
            pane => (account, create) => StartAgentInPaneAsync(pane, account, owner => create(owner, (80, 24))),
            CaptureAgentSplit, NoRoomToSplit,
            () => { if (!tools.IsVisible) ActiveTerminal.Focus(); },
            () => { if (!alcPanel.IsVisible && !tools.IsVisible) ActiveTerminal.Focus(); }, QueueHome));

    private AgentPlace? CaptureAgentSplit(WorkspaceAxis axis) => CaptureSplit(axis) is not { } target ? null :
        async (account, create) =>
            (await SplitAsync(target, PaneStart.Agent(account, Services.SessionProfiles, create), Refuse))?.Controller.Current;

    internal IAgentStartDialogs? StartDialogs { get => AgentLauncher.StartDialogs; set => AgentLauncher.StartDialogs = value; }
    internal Func<IAgentAdapter, CliCandidate?>? StartLookup
    {
        get => AgentLauncher.StartLookup;
        set => AgentLauncher.StartLookup = value;
    }
    internal bool StartingAgent => discoveringCli;
    internal Task<SessionInfo?> StartAgentAsync(AgentLaunch launch, Guid? paneId = null) =>
        AgentLauncher.StartAgentAsync(launch, paneId);
    internal Task<SessionInfo?> SplitWithAgentAsync(Guid profileId, WorkspaceAxis axis) =>
        AgentLauncher.SplitWithAgentAsync(new AgentLaunch(profileId), axis);
    internal Task<bool> ApproveAgentProgramAsync(string adapterId) => AgentLauncher.ApproveAgentProgramAsync(adapterId);
    private void SayAgent(string message, NoticeSeverity severity) => Notify(message, severity);

    private AgentAccountActions AccountActions => field ??= new(Services.Accounts, Services.SignIns, AgentLauncher,
        Notices, Contributed, () => OpenSettingsTargetAsync(new SettingsTarget("agents")), AddAgentAccountAsync,
        AgentAccountsChanged, adapterId => settingsView?.AgentAccounts.ProgramApproved(adapterId), Seen);

    private void ConfigureAgentAccounts()
    {
        controller.ProfilesReported = Services.SessionProfiles.Replace;
        Opened += (_, _) => AccountActions.Open();
        Closed += (_, _) => AccountActions.Dispose();
    }

    private void AgentAccountsChanged()
    {
        ShowAgentStartChoices();
        Refresh();
        UpdateScreenTabLabels();
        settingsView?.AgentAccounts.RefreshAccounts();
    }

    private string AccountTitle(SessionInfo session) => AccountActions.AccountTitle(session);
    private WorkspaceCommand WithSignInState(WorkspaceCommand command) => AccountActions.WithSignInState(command);
    private AccountMenu BuildAccountMenu(WorkspaceAxis? axis = null, Func<bool>? select = null) =>
        AccountActions.BuildAccountMenu(axis, select);

    private async Task AddAgentAccountAsync()
    {
        await OpenSettingsTargetAsync(new SettingsTarget("agents"));
        if (tools.Current == "Settings") settingsView?.AgentAccounts.NewAccount();
    }

    private WaitingAgentButton WaitingAgents => field ??= new(ActionButton("", WorkspaceButtonVariant.Ghost),
        Services.AgentStates, () => bindings.Text(WorkspaceActionIds.AgentNextWaiting), () => ActiveController.Current?.Id,
        () => CommandsAvailable, Seen, Notices, session => SelectAsync(session));

    private Button BuildWaitingAgents() => WaitingAgents.Build(agentBrushes);
    private void ShowWaitingAgents() => WaitingAgents.ShowWaitingAgents();
    private WorkspaceCommand NextWaitingAgentCommand() => WaitingAgents.Command();

    Guid? IAgentWindow.ViewedSession =>
        IsActive && IsVisible && WindowState != WindowState.Minimized && !closing && !tools.IsVisible &&
        !Dialogs.IsOpen ? ActiveController.Current?.Id : null;

    bool IAgentWindow.FlashesForAgents => settings.Current.FlashOnAgentAttention != false;

    bool IAgentWindow.Shows(Guid session) => !closing && tabs.Views.Any(tab => paneState.SessionsOf(tab).Contains(session));

    void IAgentWindow.FlashForAgent()
    {
        // A hidden session has no taskbar button. In the active window its tab already shows the agent.
        var shown = ShownInFrame;
        if (ReferenceEquals(shown, this) || !shown.IsActive) TaskbarFlash.Flash(shown);
    }
}
