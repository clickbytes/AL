using AL.Agents;
using AL.Discovery;

namespace AL.Desktop;

/// <summary>What the saved approvals say about the program of an agent.</summary>
/// <param name="Approval">The confirmed file, or null when there is none to run.</param>
/// <param name="Changed">The file was approved before and is different now.</param>
internal readonly record struct RememberedApproval(CliApproval? Approval, bool Changed = false);

/// <summary>The approval that needs no dialog: the user confirmed this exact file before.</summary>
internal static class AgentApprovals
{
    /// <summary>Gives no approval when no executable is found, or it is new or has changed. Never asks.</summary>
    internal static Task<RememberedApproval> FindRememberedAsync(IAgentAdapter adapter, CancellationToken ct) =>
        FindRememberedAsync(adapter, DiscoveryController.PathEntries(), DiscoveryController.PathExtensions(),
            RememberedApprovals.Open, ct);

    internal static async Task<RememberedApproval> FindRememberedAsync(IAgentAdapter adapter, string[] pathEntries,
        string[] pathExtensions, Func<RememberedApprovals> remembered, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        try
        {
            var snapshot = await Task.Run(() =>
                AgentExecutables.Find(adapter, pathEntries, pathExtensions, remembered) is { } candidate
                    ? CliDiscovery.PrepareApproval(candidate, pathEntries, pathExtensions) : null, ct);
            if (snapshot is null) return default;
            var comparison = await remembered().CompareAsync(snapshot);
            ct.ThrowIfCancellationRequested();
            if (comparison.Change != CliApprovalChange.Unchanged)
                return new(null, comparison.Change == CliApprovalChange.Changed);
            // It can change between the comparison and this second look at the file.
            var approval = await Task.Run(() => CliDiscovery.Approve(snapshot, pathEntries, pathExtensions), ct);
            return new(approval, approval is null);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return default;
        }
    }
}
