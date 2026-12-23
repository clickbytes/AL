namespace AL.Agents;

/// <summary>
/// Turns what one agent process shows into its run. It decides when a conversation counts as used and when the CLI
/// has to be asked for its ID. It reads no clock, starts nothing and saves nothing.
/// </summary>
/// <param name="startedWith">The conversation the process was started with, when AL named one.</param>
public sealed class AgentRunLog(AgentRun run, string? startedWith)
{
    private long reported = -1;
    private bool unnamed;

    public AgentRun Run { get; private set; } = run;

    /// <summary>A message was sent in a conversation whose ID is not known yet.</summary>
    public bool NeedsConversation => unnamed && Run.Ended is null;

    /// <summary>The conversations that this process can have open without any further question to the CLI.</summary>
    public IEnumerable<string> Known => Run.Conversations.Select(item => item.Id).Concat(startedWith is null ? [] : [startedWith]).Distinct();

    /// <param name="changed">Marks one report. A repeated one changes nothing.</param>
    /// <returns>True when the run changed.</returns>
    public bool Report(AgentRunState state, long changed, DateTimeOffset now)
    {
        if (changed == reported || Run.Ended is not null) return false;
        var before = Run.State;
        reported = changed;
        // Only these two follow a message. A sign-in or a question about the folder can come before any.
        if (state is AgentRunState.Working or AgentRunState.Done)
        {
            // After a permission the same message goes on, so the conversation is still the same.
            var continues = before is AgentRunState.Working or AgentRunState.Waiting && (unnamed || Run.Conversations.Count > 0);
            if (!continues) unnamed = true;
            else if (!unnamed) Run = Run.WithUse(Run.Conversations[^1].Id, now);
        }
        Run = Run with { State = state };
        return true;
    }

    /// <summary>The conversation of the last message.</summary>
    public void Name(string conversation, DateTimeOffset now)
    {
        if (!NeedsConversation) return;
        unnamed = false;
        Run = Run.WithUse(ConversationId.Require(conversation), now);
    }

    public void End(AgentRunEnd end, DateTimeOffset now)
    {
        if (Run.Ended is not null) return;
        // The CLI never answered. The conversation it was started with is then the best known one.
        if (unnamed && Run.Conversations.Count == 0 && startedWith is not null) Run = Run.WithUse(startedWith, now);
        Run = Run with { Ended = now, End = end };
    }
}
