namespace AL.Agents;

public enum AgentStatusFailure { None, NotStarted, TimedOut, TooMuchOutput, UnexpectedOutput }

/// <summary>What a status command said. It carries none of the output, which can contain an email address.</summary>
public sealed record AgentStatusResult(AgentSignInState State, AgentStatusFailure Failure = AgentStatusFailure.None);

/// <summary>Asks the CLI of one profile whether it is signed in. The output goes to the adapter and nowhere else.</summary>
public static class AgentStatusCheck
{
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(10);

    /// <param name="executable">The full path of a native executable that the user approved.</param>
    /// <exception cref="OperationCanceledException">The started processes have then been ended.</exception>
    public static async Task<AgentStatusResult> RunAsync(IAgentAdapter adapter, AgentAccount account, string executable,
        CancellationToken cancellation, TimeSpan? timeLimit = null)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(executable);
        var outcome = await AgentCommandRunner.RunAsync(adapter, account, executable, new(adapter.StatusArguments),
            timeLimit ?? TimeLimit, cancellation).ConfigureAwait(false);
        if (outcome.Result is not { } result) return new(AgentSignInState.Unknown, outcome.Failure);
        var state = adapter.ReadStatus(result);
        return new(state, state == AgentSignInState.Unknown ? AgentStatusFailure.UnexpectedOutput : AgentStatusFailure.None);
    }
}
