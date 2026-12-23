using AL.Agents;
using AL.Discovery;

namespace AL.Desktop;

/// <summary>The approval that needs no dialog: the user confirmed this exact file before.</summary>
internal static class AgentApprovals
{
    /// <summary>Returns null when no executable is found, or it is new or has changed. Never asks.</summary>
    internal static Task<CliApproval?> FindRememberedAsync(IAgentAdapter adapter, CancellationToken ct) =>
        FindRememberedAsync(adapter, DiscoveryController.PathEntries(), DiscoveryController.PathExtensions(),
            RememberedApprovals.Open, ct);

    internal static async Task<CliApproval?> FindRememberedAsync(IAgentAdapter adapter, string[] pathEntries,
        string[] pathExtensions, Func<RememberedApprovals> remembered, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        try
        {
            var snapshot = await Task.Run(() =>
                AgentExecutables.Find(adapter, pathEntries, pathExtensions, remembered) is { } candidate
                    ? CliDiscovery.PrepareApproval(candidate, pathEntries, pathExtensions) : null, ct);
            if (snapshot is null) return null;
            var comparison = await remembered().CompareAsync(snapshot);
            ct.ThrowIfCancellationRequested();
            return comparison.Change == CliApprovalChange.Unchanged
                ? await Task.Run(() => CliDiscovery.Approve(snapshot, pathEntries, pathExtensions), ct) : null;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return null;
        }
    }
}
