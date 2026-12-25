using AL.Agents;
using AL.Discovery;

namespace AL.Desktop;

/// <summary>
/// Approves the program of an agent without starting it. It gives the same approval as the review of a start: the
/// exact file with its fingerprint, which is asked for again when the file changes.
/// </summary>
internal sealed class AgentProgramApproval(IAgentStartDialogs dialogs,
    Func<string, CliApprovalSnapshot, CliApprovalComparison, Task<bool>> review, Action<string> say, Func<bool> current,
    Func<IAgentAdapter, CliCandidate?>? find = null, Func<RememberedApprovals>? remembered = null)
{
    private readonly Func<RememberedApprovals> remembered = remembered ?? RememberedApprovals.Open;

    /// <summary>False when nothing was approved.</summary>
    internal async Task<bool> RunAsync(IAgentAdapter adapter)
    {
        var candidate = await Task.Run(() => find is not null ? find(adapter) : AgentExecutables.Find(adapter,
            DiscoveryController.PathEntries(), DiscoveryController.PathExtensions(), remembered));
        if (!current()) return false;
        // A file outside PATH comes from an earlier approval.
        var earlier = candidate is { Source: CliSource.Manual };
        candidate ??= await ChooseAsync(adapter, unusable: null);
        if (candidate is null) return false;

        var snapshot = await PrepareAsync(candidate);
        if (!current()) return false;
        string? unusable = null;
        if (snapshot is null && earlier)
        {
            unusable = candidate.FullPath;
            if (await ChooseAsync(adapter, unusable) is not { } other) return false;
            snapshot = await PrepareAsync(other);
            if (!current()) return false;
        }
        if (snapshot is null) return Stop("The executable is unavailable or changed. Nothing was approved.");

        // The store saves a confirmed review only. An approval has no folder and no arguments.
        var confirmed = await remembered().ReviewAsync(snapshot, async comparison =>
            await review($"Approve {adapter.DisplayName} program", snapshot, comparison)
                ? new CliLaunchInput("", []) : null, say);
        if (confirmed is null || !current()) return false;
        if (await Task.Run(() => CliDiscovery.Approve(snapshot, DiscoveryController.PathEntries(),
                DiscoveryController.PathExtensions())) is null)
            return Stop("The executable or its provenance changed. Review it again.");
        if (unusable is not null) await remembered().ReplaceAsync(unusable, snapshot, say);
        return true;
    }

    private static Task<CliApprovalSnapshot?> PrepareAsync(CliCandidate candidate) => Task.Run(() =>
        CliDiscovery.PrepareApproval(candidate, DiscoveryController.PathEntries(), DiscoveryController.PathExtensions()));

    // Null after the reason was said, or when the user or the window gave up.
    private async Task<CliCandidate?> ChooseAsync(IAgentAdapter adapter, string? unusable)
    {
        var chosen = await AgentStartSteps.ChooseProgramAsync(dialogs, adapter, unusable, current);
        if (!current() || chosen is null) return null;
        var candidate = await Task.Run(() => AgentExecutables.ForAdapter(adapter, chosen.FullPath));
        if (candidate is null) say($"Choose {adapter.ExecutableName}.exe or its package wrapper. Nothing was approved.");
        return candidate;
    }

    private bool Stop(string message)
    {
        say(message);
        return false;
    }
}
