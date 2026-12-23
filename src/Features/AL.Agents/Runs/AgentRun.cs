namespace AL.Agents;

/// <summary>What the program of a run last reported about itself. Only ever displayed.</summary>
public enum AgentRunState { Unknown, Idle, Working, Waiting, Done, Failed }

/// <summary>How the process of a run ended.</summary>
public enum AgentRunEnd
{
    /// <summary>The process ended itself.</summary>
    Exited,
    /// <summary>The user ended the terminal.</summary>
    Closed,
    /// <summary>The session host stopped and took its terminals with it.</summary>
    HostStopped,
    /// <summary>The terminal failed.</summary>
    Failed
}

/// <summary>A conversation that received at least one message during the run.</summary>
public sealed record AgentRunConversation(string Id, DateTimeOffset FirstUsed, DateTimeOffset LastUsed);

/// <summary>
/// One process of an agent CLI, from its start to its end. One run can pass through several conversations, and one
/// conversation can have several runs. It never holds text of a conversation.
/// </summary>
/// <param name="Id">The ID of its terminal session.</param>
/// <param name="StartedWith">The conversation the process was started with, when AL named one. It may have no message yet.</param>
/// <param name="Conversations">In the order of their first message. The last one is the current one.</param>
public sealed record AgentRun(Guid Id, string AdapterId, Guid ProfileId, string Folder, int ProcessId, long ProcessStartedUtcTicks,
    DateTimeOffset Started, IReadOnlyList<AgentRunConversation> Conversations, AgentRunState State = AgentRunState.Unknown,
    DateTimeOffset? Ended = null, AgentRunEnd? End = null, string? StartedWith = null)
{
    /// <summary>The conversation that the process has open, as far as AL knows.</summary>
    public string? Current => Conversations.Count > 0 ? Conversations[^1].Id : StartedWith;

    /// <summary>
    /// True when the only conversation was named at the end, from the start, because the CLI never confirmed the first
    /// message. After a clear inside the CLI that message went to another conversation, and this one is empty.
    /// </summary>
    public bool EndedUnconfirmed =>
        Ended is { } end && Conversations is [{ } only] && only.Id == StartedWith && only.FirstUsed == end;

    /// <summary>The end when there is one, otherwise the last known activity.</summary>
    public DateTimeOffset LastActive => Ended ?? (Conversations.Count > 0 ? Conversations.Max(item => item.LastUsed) : Started);

    /// <summary>Records a message in a conversation, which becomes the current one.</summary>
    internal AgentRun WithUse(string conversation, DateTimeOffset at)
    {
        var known = Conversations.FirstOrDefault(item => item.Id == conversation);
        var used = known is null ? new AgentRunConversation(conversation, at, at) : known with { LastUsed = at };
        return this with { Conversations = [.. Conversations.Where(item => item.Id != conversation).TakeLast(MaximumConversations - 1), used] };
    }

    internal const int MaximumConversations = 100;
}
