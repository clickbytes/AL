using AL.Discovery;

namespace AL.Desktop;

internal sealed class RememberedApprovals(CliApprovalStore store)
{
    internal static RememberedApprovals Open()
    {
        var folder = DesktopDataFolder.Resolve("Approvals", "AL-approval-tests", "The approvals folder is unavailable.", out _);
        return new RememberedApprovals(new CliApprovalStore(Path.Combine(folder, "cli-approvals.json")));
    }

    internal IReadOnlyList<string> ApprovedPaths(string providerId) => store.ApprovedPaths(providerId);

    internal Task<CliApprovalComparison> CompareAsync(CliApprovalSnapshot snapshot) =>
        Task.Run(() => store.Compare(snapshot));

    // Only a confirmed review is saved. A cancelled one leaves the previous decision in place.
    internal async Task<CliLaunchInput?> ReviewAsync(CliApprovalSnapshot snapshot,
        Func<CliApprovalComparison, Task<CliLaunchInput?>> review, Action<string> message)
    {
        var comparison = await CompareAsync(snapshot);
        var input = await review(comparison);
        if (input is null) return null;
        await SaveAsync(snapshot, replacedPath: null, message);
        return input;
    }

    /// <summary>Call only for a file that the user approved in place of one that can no longer run.</summary>
    internal Task ReplaceAsync(string unusablePath, CliApprovalSnapshot approved, Action<string> message) =>
        SaveAsync(approved, unusablePath, message);

    private async Task SaveAsync(CliApprovalSnapshot snapshot, string? replacedPath, Action<string> message)
    {
        try
        {
            if (await Task.Run(() => store.Remember(snapshot, replacedPath)) != CliApprovalStoreState.Ready)
                message("This approval was not saved. Repair or remove the approvals file.");
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            message($"This approval was not saved. {failure.Message}");
        }
    }
}
