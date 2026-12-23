using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>
/// The conversation each live session was started with, so that it is not resumed twice. Memory only, shared by all
/// windows, UI thread only. A conversation picked inside the CLI, and the copy made by a fork, are not known here.
/// </summary>
internal sealed class AgentConversations
{
    private readonly Dictionary<Guid, (Guid Generation, Guid Conversation)> started = [];

    internal static AgentConversations Shared { get; } = new();

    internal void Record(Guid generation, Guid sessionId, string conversationId)
    {
        if (generation != Guid.Empty && Guid.TryParse(conversationId, out var conversation))
            started[sessionId] = (generation, conversation);
    }

    /// <summary>The live session of the conversation. The inventory must be a fresh one of this host generation.</summary>
    internal Guid? FindOpen(string conversationId, Guid generation, IReadOnlyList<SessionInfo> sessions)
    {
        var live = sessions.Where(session => !session.Exited).Select(session => session.Id).ToHashSet();
        foreach (var ended in started.Where(entry => entry.Value.Generation == generation && !live.Contains(entry.Key))
            .Select(entry => entry.Key).ToArray())
            started.Remove(ended);
        if (!Guid.TryParse(conversationId, out var wanted)) return null;
        foreach (var (session, entry) in started)
            if (entry.Generation == generation && entry.Conversation == wanted) return session;
        return null;
    }
}
