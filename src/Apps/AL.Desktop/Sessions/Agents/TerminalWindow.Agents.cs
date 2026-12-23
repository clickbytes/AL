using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>One request to start an agent. Without a folder the user chooses one.</summary>
internal sealed record AgentLaunch(Guid ProfileId, AgentStartMode Start = AgentStartMode.New,
    string? ConversationId = null, string? Folder = null);

internal sealed partial class TerminalWindow
{
    /// <summary>The one path that starts an agent. Returns null when nothing was started and says why.</summary>
    internal Task<SessionInfo?> StartAgentAsync(AgentLaunch launch)
    {
        ArgumentNullException.ThrowIfNull(launch);
        controller.SetMessage("Starting agents is not available yet.");
        return Task.FromResult<SessionInfo?>(null);
    }
}
