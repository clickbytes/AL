using AL.Agents;
using AL.Discovery;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>One request to start an agent. Without a folder the user chooses one.</summary>
/// <param name="AskFolder">Ask even when the current terminal has a folder.</param>
internal sealed record AgentLaunch(Guid ProfileId, AgentStartMode Start = AgentStartMode.New,
    string? ConversationId = null, string? Folder = null, bool AskFolder = false);

/// <summary>Capture the destination before any dialog. Returning null from Split means there is no room.</summary>
internal sealed record AgentLaunchTargets(Func<Guid, AgentPlace> Saved, Func<WorkspaceAxis, AgentPlace?> Split,
    string NoRoom, Action FocusSplit, Action FocusStarted, Action Finished);

/// <summary>Shares the CLI review guard across agent starts, account shells and program approvals.</summary>
internal sealed class AgentLaunchCoordinator(SessionController controller, IWindowLife life, WindowPhases phases,
    TerminalLaunch cli, Func<string, BusyIndicator.Operation> begin, INotices notices,
    Func<AgentPlace?, Action<string>?, AgentStartWindow> window, AgentLaunchTargets targets)
{
    private readonly AgentStartFlow agentStarts = new();

    /// <summary>Replace the questions and the search for the CLI in a probe.</summary>
    internal IAgentStartDialogs? StartDialogs { get; set; }
    internal Func<IAgentAdapter, CliCandidate?>? StartLookup { get; set; }
    /// <summary>
    /// Starts an agent on a new screen, or in the given empty saved pane.
    /// Returns null when nothing was started or the pane cannot show it, and says why.
    /// </summary>
    internal Task<SessionInfo?> StartAgentAsync(AgentLaunch launch, Guid? paneId = null)
    {
        ArgumentNullException.ThrowIfNull(launch);
        return RunAgentStartAsync(steps => agentStarts.StartAgentAsync(launch, steps),
            paneId is { } pane ? targets.Saved(pane) : null);
    }

    /// <summary>Starts an agent in a new pane beside the active one. A changed screen starts nothing.</summary>
    internal async Task<SessionInfo?> SplitWithAgentAsync(AgentLaunch launch, WorkspaceAxis axis)
    {
        if (phases.IsChangingLayout)
        {
            notices.Post("Wait for the current layout change to finish.", NoticeSeverity.Warning);
            return null;
        }
        // Captured before the questions: the pane belongs beside the terminal that the user split.
        if (targets.Split(axis) is not { } target)
        {
            notices.Post(targets.NoRoom, NoticeSeverity.Warning);
            return null;
        }
        // A closed question gives the focus back to the terminal that had it, and that selects its pane.
        targets.FocusSplit();
        return await RunAgentStartAsync(steps => agentStarts.StartAgentAsync(launch, steps), target);
    }

    /// <summary>Opens the default shell with the account's environment.</summary>
    internal Task<SessionInfo?> StartAgentShellAsync(Guid profileId) =>
        RunAgentStartAsync(steps => agentStarts.StartShellAsync(profileId, steps));

    private async Task<SessionInfo?> RunAgentStartAsync(Func<IAgentStartSteps, Task<SessionInfo?>> start,
        AgentPlace? place = null)
    {
        // Shares the guard of command-line discovery: both open the same review dialogs.
        if (life.Ending) return null;
        if (cli.Discovering || controller.Busy)
        {
            notices.Post("Finish the current launch or host operation first.", NoticeSeverity.Warning);
            return null;
        }
        if (!controller.Connected)
        {
            notices.Post("Connect to the session host first.", NoticeSeverity.Warning);
            return null;
        }
        cli.Discovering = true;
        try
        {
            using var pending = begin("Preparing agent launch…");
            var target = window(place, message => pending.Message = message);
            var started = await start(new AgentStartSteps(target, StartDialogs ?? new AgentStartDialogs(cli.Dialogs, Refuse),
                target.Domain, StartLookup));
            if (started is not null && !life.Ending) targets.FocusStarted();
            return started;
        }
        finally
        {
            cli.Discovering = false;
            targets.Finished();
        }
    }

    /// <summary>Approves the program of an agent from the accounts page. No terminal starts.</summary>
    internal async Task<bool> ApproveAgentProgramAsync(string adapterId)
    {
        if (life.Ending || AgentCatalog.BuiltIn.Find(adapterId) is not { } adapter) return false;
        if (cli.Discovering)
        {
            notices.Post("Finish the current launch or host operation first.", NoticeSeverity.Warning);
            return false;
        }
        // Shares the guard of the starts: both open the same dialogs.
        cli.Discovering = true;
        try
        {
            return await new AgentProgramApproval(StartDialogs ?? new AgentStartDialogs(cli.Dialogs, Refuse, "Review program"),
                cli.Dialogs.ShowApprovalAsync, Refuse, () => !life.Ending, StartLookup).RunAsync(adapter);
        }
        finally { cli.Discovering = false; }
    }

    internal async Task<string?> AccountFolderAsync(Guid profileId)
    {
        IAgentStartWindow target = window(null, null);
        var found = await AgentStartFolder.FindAsync(profileId, target.KnownFolderAsync, target.ChoseFolderBeforeAsync,
            target.LastRunFolderAsync, () => target.Current);
        return found.Folder;
    }

    private void Refuse(string message) => notices.Post(message, NoticeSeverity.Warning);
}
