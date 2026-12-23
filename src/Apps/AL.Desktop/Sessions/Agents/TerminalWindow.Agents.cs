using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>One request to start an agent. Without a folder the user chooses one.</summary>
/// <param name="AskFolder">Ask even when the current terminal has a folder.</param>
internal sealed record AgentLaunch(Guid ProfileId, AgentStartMode Start = AgentStartMode.New,
    string? ConversationId = null, string? Folder = null, bool AskFolder = false);

internal sealed partial class TerminalWindow
{
    private readonly AgentStartFlow agentStarts = new();

    /// <summary>
    /// The one path that starts an agent: on a new screen, or in the given empty saved pane.
    /// Returns null when nothing was started or the pane cannot show it, and says why.
    /// </summary>
    internal Task<SessionInfo?> StartAgentAsync(AgentLaunch launch, Guid? paneId = null)
    {
        ArgumentNullException.ThrowIfNull(launch);
        return RunAgentStartAsync(steps => agentStarts.StartAgentAsync(launch, steps), paneId);
    }

    /// <summary>Opens the default shell with the account's environment.</summary>
    internal Task<SessionInfo?> StartAgentShellAsync(Guid profileId) =>
        RunAgentStartAsync(steps => agentStarts.StartShellAsync(profileId, steps));

    private async Task<SessionInfo?> RunAgentStartAsync(Func<IAgentStartSteps, Task<SessionInfo?>> start, Guid? paneId = null)
    {
        // Shares the guard of command-line discovery: both open the same review dialogs.
        if (closing) return null;
        if (discoveringCli || controller.Busy)
        {
            SayAgent("Finish the current launch or host operation first.");
            return null;
        }
        if (!controller.Connected)
        {
            SayAgent("Connect to the session host first.");
            return null;
        }
        if (!AllowsAction(AL.Commands.CapabilityRegistry.NewSession))
        {
            SayAgent("Session creation is unavailable.");
            return null;
        }
        discoveringCli = true;
        try
        {
            var started = await start(AgentSteps(paneId));
            if (started is not null && !closing && !alcPanel.IsVisible && !tools.IsVisible) ActiveTerminal.Focus();
            return started;
        }
        finally { discoveringCli = false; }
    }

    // A split pane shows its own controller's message, so the status line is set as well.
    private void SayAgent(string message)
    {
        controller.SetMessage(message);
        status.Text = message;
    }
}
