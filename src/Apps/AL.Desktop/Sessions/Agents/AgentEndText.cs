using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>What to say about a terminal that ended. Its last output is gone, so an agent that never ran needs a hint.</summary>
internal static class AgentEndText
{
    internal const string Refused = "The agent ended right after it started. If you did not close it, an older version " +
        "may refuse options that AL uses. Update the agent and start it again.";
    private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(5);

    internal static string For(SessionInfo? ended, bool agent, DateTime utcNow, string otherwise) =>
        agent && ended is not null && utcNow.Ticks - ended.StartedUtcTicks < StartLimit.Ticks ? Refused : otherwise;
}
