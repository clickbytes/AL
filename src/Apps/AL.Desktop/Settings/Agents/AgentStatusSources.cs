using AL.Agents;
using AL.Discovery;

namespace AL.Desktop;

/// <summary>What the accounts page runs to learn whether a profile is signed in. Tests replace both.</summary>
internal static class AgentStatusSources
{
    /// <summary>The executable that the user approved earlier for this CLI, or null.</summary>
    // Connect the remembered approvals here (AgentApprovals.FindRememberedAsync).
    internal static Func<IAgentAdapter, CancellationToken, Task<CliApproval?>> FindRemembered { get; set; } =
        (_, _) => Task.FromResult<CliApproval?>(null);

    /// <summary>Returns null when the approved file is no longer the one that was approved.</summary>
    internal static Func<IAgentAdapter, AgentAccount, CliApproval, CancellationToken, Task<AgentStatusResult?>> CheckStatus
    { get; set; } = (adapter, account, approval, cancellation) => Task.Run(async () =>
        CliDiscovery.IsApproved(approval, DiscoveryController.PathEntries(), DiscoveryController.PathExtensions())
            ? await AgentStatusCheck.RunAsync(adapter, account, approval.Candidate.FullPath, cancellation)
            : null, cancellation);
}
