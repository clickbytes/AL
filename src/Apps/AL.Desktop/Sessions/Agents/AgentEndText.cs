using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>What to say about a terminal that ended. Its last output is gone, so an agent that never ran needs a hint.</summary>
internal static class AgentEndText
{
    internal const string Refused = "The agent ended right after it started. If this happens again, update the agent: " +
        "an older version can refuse options that AL uses.";
    private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(5);

    internal static string For(SessionInfo? ended, bool agent, DateTime utcNow, string otherwise) =>
        agent && ended is not null && utcNow.Ticks - ended.StartedUtcTicks < StartLimit.Ticks ? Refused : otherwise;
}
