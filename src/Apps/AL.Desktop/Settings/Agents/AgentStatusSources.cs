using AL.Agents;
using AL.Discovery;

namespace AL.Desktop;

/// <summary>What the accounts page runs to learn whether a profile is signed in. Tests replace both.</summary>
internal static class AgentStatusSources
{
    /// <summary>The executable that the user approved earlier for this CLI.</summary>
    internal static Func<IAgentAdapter, CancellationToken, Task<RememberedApproval>> FindRemembered { get; set; } =
        AgentApprovals.FindRememberedAsync;

    /// <summary>Returns null when the approved file is no longer the one that was approved.</summary>
    internal static Func<IAgentAdapter, AgentAccount, CliApproval, CancellationToken, Task<AgentStatusResult?>> CheckStatus
    { get; set; } = (adapter, account, approval, cancellation) => Task.Run(() => WhileApprovedAsync(approval,
        () => AgentStatusCheck.RunAsync(adapter, account, approval.Candidate.FullPath, cancellation)), cancellation);

    /// <summary>
    /// Runs the action only for the approved file, and keeps anyone from writing, renaming or deleting it from the
    /// comparison of its fingerprint until the action is done. Returns null without running it otherwise.
    /// </summary>
    internal static async Task<T?> WhileApprovedAsync<T>(CliApproval approval, Func<Task<T>> run) where T : class
    {
        FileStream held;
        try { held = new FileStream(approval.Candidate.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read); }
        // A file that is gone or is being written is not the approved one.
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { return null; }
        using (held)
            return CliDiscovery.IsApproved(approval, DiscoveryController.PathEntries(),
                DiscoveryController.PathExtensions()) ? await run() : null;
    }
}
