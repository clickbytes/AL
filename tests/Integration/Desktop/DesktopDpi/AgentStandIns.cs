using AL.Agents;
using AL.Desktop;
using AL.Discovery;

/// <summary>Sign-in answers that run no CLI: the folder name of an account decides its state.</summary>
internal static class AgentStandIns
{
    /// <summary>While set, a started check stays unanswered until it is cancelled.</summary>
    internal static List<CancellationToken>? Held;

    /// <summary>Ends the checks of the account in the folder "held", which stay unanswered until then.</summary>
    internal static readonly TaskCompletionSource AnswerBusy = new();

    /// <summary>While set, Codex needs the real remembered approval of the stand-in program in that folder.</summary>
    internal static string? ApprovalTools;

    /// <summary>The checks of Codex that needed that approval and got past it.</summary>
    internal static int FixtureRuns;

    // A view keeps the stand-ins that were installed when it was opened.
    internal static void Install()
    {
        var approval = new CliApproval(new CliCandidate("claude", "Claude Code", @"C:\al-tests-absent\claude.exe",
            CliSource.Manual, null, null, CliFileKind.NativeExecutable), new CliFileIdentity(1, DateTime.UnixEpoch, "00"));
        AgentStatusSources.FindRemembered = (adapter, cancellation) => ApprovalTools is { } tools && adapter.Id == "codex"
            ? AgentApprovals.FindRememberedAsync(adapter, [tools], [".EXE"], RememberedApprovals.Open, cancellation)
            : Task.FromResult(new RememberedApproval(approval));
        AgentStatusSources.CheckStatus = (adapter, account, approved, cancellation) =>
        {
            if (ApprovalTools is not null && adapter.Id == "codex") FixtureRuns++;
            var name = Path.GetFileName(((ConfigDirectoryAccount)account).Directory);
            if (name == "held" && Held is null) return AnswerWhenAskedAsync(cancellation);
            if (Held is { } pending)
            {
                lock (pending) pending.Add(cancellation);
                var unanswered = new TaskCompletionSource<AgentStatusResult?>();
                cancellation.Register(() => unanswered.TrySetCanceled(cancellation));
                return unanswered.Task;
            }
            return Task.FromResult<AgentStatusResult?>(name switch
            {
                "typed" or "signed-out" => new(AgentSignInState.SignedOut),
                "Fresh" or "late" => new(AgentSignInState.Unknown, AgentStatusFailure.TimedOut),
                _ => new(AgentSignInState.SignedIn)
            });
        };
    }

    private static async Task<AgentStatusResult?> AnswerWhenAskedAsync(CancellationToken cancellation)
    {
        await AnswerBusy.Task.WaitAsync(cancellation);
        return new(AgentSignInState.SignedIn);
    }
}
