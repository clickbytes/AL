namespace AL.Agents;

/// <summary>What AL knows about a running agent process.</summary>
/// <param name="Title">The terminal title the process has set, or null.</param>
public sealed record AgentProcessClue(int ProcessId, string? Title);

/// <summary>
/// How the CLI tells which conversation one of its running processes has open. The answer can also contain text of
/// conversations: only the ID may leave <see cref="Read"/>.
/// </summary>
public interface IAgentConversationLookup
{
    IReadOnlyList<string> Arguments { get; }

    /// <summary>What the command reads, or null when it needs nothing and ends by itself.</summary>
    string? Input { get; }

    /// <summary>False when the CLI knows only processes that still run.</summary>
    bool AnswersAfterEnd { get; }

    /// <summary>True for the output line that completes the answer. Used only together with <see cref="Input"/>.</summary>
    bool IsAnswer(string line);

    /// <summary>The one of these conversations that the process shows without asking the CLI, or null.</summary>
    string? Recognize(AgentProcessClue clue, IEnumerable<string> known);

    /// <summary>False when the process has not shown enough to find its conversation.</summary>
    bool CanAsk(AgentProcessClue clue);

    /// <summary>The conversation of the process, or null when the output does not name exactly one.</summary>
    string? Read(AgentProcessClue clue, string output);
}

/// <summary>Asks the CLI of one account for the conversation of a running process.</summary>
public static class AgentConversationQuery
{
    // An answer lists recent conversations with their first message.
    private const int MaximumCharacters = 16 * 1024 * 1024;
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(10);

    /// <returns>Null when the CLI gave no usable answer.</returns>
    public static async Task<string?> RunAsync(IAgentAdapter adapter, AgentAccount account, string executable,
        AgentProcessClue clue, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        if (adapter.Conversations is not { } lookup || !lookup.CanAsk(clue)) return null;
        var command = new AgentCommand(lookup.Arguments, lookup.Input, lookup.Input is null ? null : lookup.IsAnswer, MaximumCharacters);
        var outcome = await AgentCommandRunner.RunAsync(adapter, account, executable, command, TimeLimit, cancellation).ConfigureAwait(false);
        return outcome.Result is { ExitCode: 0 } result && lookup.Read(clue, result.Output) is { } id && ConversationId.IsValid(id)
            ? id : null;
    }
}
