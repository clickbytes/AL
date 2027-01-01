using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>What a terminal shows about its agent. A higher value is more urgent.</summary>
internal enum AgentDisplayState { Done, Working, Failed, Waiting }

/// <param name="App">The short program name the host restricted. It is the only reported text that is shown.</param>
internal sealed record AgentStatus(AgentDisplayState State, ProgramBlock? Block, string? App, long ChangedUtcTicks)
{
    /// <summary>Null for an idle program: it shows nothing, like a terminal without a report.</summary>
    internal static AgentStatus? From(ProgramReport report)
    {
        AgentDisplayState? state = report.State switch
        {
            ProgramState.Working => AgentDisplayState.Working,
            ProgramState.Blocked => AgentDisplayState.Waiting,
            ProgramState.Done => AgentDisplayState.Done,
            ProgramState.Error => AgentDisplayState.Failed,
            _ => null
        };
        return state is { } shown ? new(shown, report.Block, report.App, report.ChangedUtcTicks) : null;
    }

    /// <summary>The most urgent of several terminals, the one that changed first among equals.</summary>
    internal static AgentStatus? Urgent(IEnumerable<AgentStatus?> statuses) => statuses.OfType<AgentStatus>()
        .OrderByDescending(status => status.State).ThenBy(status => status.ChangedUtcTicks).FirstOrDefault();

    internal string Text => State switch
    {
        AgentDisplayState.Working => "Working",
        AgentDisplayState.Done => "Done",
        AgentDisplayState.Failed => "Failed",
        _ => Block switch
        {
            ProgramBlock.Permission => "Waiting for permission",
            ProgramBlock.Question => "Waiting for an answer",
            ProgramBlock.Auth => "Waiting for sign-in",
            _ => "Waiting for you"
        }
    };

    internal string Description => App is null ? Text : $"{Text} · {App}";
}
