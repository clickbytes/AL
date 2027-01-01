using AL.Agents;
using AL.Discovery;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>One request to start an agent. Without a folder the user chooses one.</summary>
/// <param name="AskFolder">Ask even when the current terminal has a folder.</param>
internal sealed record AgentLaunch(Guid ProfileId, AgentStartMode Start = AgentStartMode.New,
    string? ConversationId = null, string? Folder = null, bool AskFolder = false);

internal sealed partial class TerminalWindow
{
    private readonly AgentStartFlow agentStarts = new();

    /// <summary>Replace the questions and the search for the CLI in a probe.</summary>
    internal IAgentStartDialogs? StartDialogs { get; set; }
    internal Func<IAgentAdapter, CliCandidate?>? StartLookup { get; set; }
    internal bool StartingAgent => discoveringCli;

    /// <summary>
    /// Starts an agent on a new screen, or in the given empty saved pane.
    /// Returns null when nothing was started or the pane cannot show it, and says why.
    /// </summary>
    internal Task<SessionInfo?> StartAgentAsync(AgentLaunch launch, Guid? paneId = null)
    {
        ArgumentNullException.ThrowIfNull(launch);
        return RunAgentStartAsync(steps => agentStarts.StartAgentAsync(launch, steps), paneId is { } pane
            ? (account, create) => StartAgentInPaneAsync(pane, account, owner => create(owner, (80, 24))) : null);
    }

    internal Task<SessionInfo?> SplitWithAgentAsync(Guid profileId, WorkspaceAxis axis) =>
        SplitWithAgentAsync(new AgentLaunch(profileId), axis);

    /// <summary>Starts an agent in a new pane beside the active one. A changed screen starts nothing.</summary>
    internal async Task<SessionInfo?> SplitWithAgentAsync(AgentLaunch launch, WorkspaceAxis axis)
    {
        if (Phases.IsChangingLayout)
        {
            SayAgent("Wait for the current layout change to finish.", NoticeSeverity.Warning);
            return null;
        }
        // Captured before the questions: the pane belongs beside the terminal that the user split.
        if (CaptureSplit(axis) is not { } target)
        {
            SayAgent(NoRoomToSplit, NoticeSeverity.Warning);
            return null;
        }
        // A closed question gives the focus back to the terminal that had it, and that selects its pane.
        if (!tools.IsVisible) ActiveTerminal.Focus();
        return await RunAgentStartAsync(steps => agentStarts.StartAgentAsync(launch, steps),
            async (account, create) =>
                (await SplitAsync(target, PaneStart.Agent(account, Services.SessionProfiles, create), Refuse))?.Controller.Current);
    }

    /// <summary>Opens the default shell with the account's environment.</summary>
    internal Task<SessionInfo?> StartAgentShellAsync(Guid profileId) =>
        RunAgentStartAsync(steps => agentStarts.StartShellAsync(profileId, steps));

    private async Task<SessionInfo?> RunAgentStartAsync(Func<IAgentStartSteps, Task<SessionInfo?>> start,
        AgentPlace? place = null)
    {
        // Shares the guard of command-line discovery: both open the same review dialogs.
        if (closing) return null;
        if (discoveringCli || controller.Busy)
        {
            SayAgent("Finish the current launch or host operation first.", NoticeSeverity.Warning);
            return null;
        }
        if (!controller.Connected)
        {
            SayAgent("Connect to the session host first.", NoticeSeverity.Warning);
            return null;
        }
        discoveringCli = true;
        try
        {
            using var activity = statusBar.Activity.Begin("Preparing agent launch…");
            var target = parts.Terminals.AgentStart(place, message => activity.Message = message);
            var started = await start(new AgentStartSteps(target, StartDialogs ?? new AgentStartDialogs(CliDialogs, Refuse),
                target.Domain, StartLookup));
            if (started is not null && !closing && !alcPanel.IsVisible && !tools.IsVisible) ActiveTerminal.Focus();
            return started;
        }
        finally
        {
            discoveringCli = false;
            QueueHome();
        }
    }

    private void SayAgent(string message, NoticeSeverity severity) => Notify(message, severity);
}
