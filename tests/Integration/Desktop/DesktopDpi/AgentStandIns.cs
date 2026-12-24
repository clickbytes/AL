using AL.Agents;
using AL.Desktop;
using AL.Discovery;

/// <summary>Sign-in answers that run no CLI: the folder name of an account decides its state.</summary>
internal static class AgentStandIns
{
    /// <summary>While set, a started check stays unanswered until it is cancelled.</summary>
    internal static List<CancellationToken>? Held;

    internal static void Install()
    {
        var approval = new CliApproval(new CliCandidate("claude", "Claude Code", @"C:\al-tests-absent\claude.exe",
            CliSource.Manual, null, null, CliFileKind.NativeExecutable), new CliFileIdentity(1, DateTime.UnixEpoch, "00"));
        AgentStatusSources.FindRemembered = (_, _) => Task.FromResult<CliApproval?>(approval);
        AgentStatusSources.CheckStatus = (_, account, _, cancellation) =>
        {
            if (Held is { } pending)
            {
                lock (pending) pending.Add(cancellation);
                var unanswered = new TaskCompletionSource<AgentStatusResult?>();
                cancellation.Register(() => unanswered.TrySetCanceled(cancellation));
                return unanswered.Task;
            }
            return Task.FromResult<AgentStatusResult?>(Path.GetFileName(((ConfigDirectoryAccount)account).Directory) switch
            {
                "typed" => new(AgentSignInState.SignedOut),
                "Fresh" => new(AgentSignInState.Unknown, AgentStatusFailure.TimedOut),
                _ => new(AgentSignInState.SignedIn)
            });
        };
    }
}
