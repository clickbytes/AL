using AL.Discovery;
using Avalonia.Platform.Storage;

namespace AL.Desktop;

/// <summary>The questions of a start. Each answers null or false when the user cancels.</summary>
internal interface IAgentStartDialogs
{
    Task<bool> ConfirmAsync(string title, string message, string action);
    Task<CliCandidate?> PickExecutableAsync();
    /// <summary>Returns the confirmed working folder.</summary>
    Task<string?> ReviewAsync(CliApprovalSnapshot snapshot, string folder);
    /// <param name="proposed">Where the picker opens. The user still chooses.</param>
    Task<string?> PickFolderAsync(string title, string? proposed = null);
}

/// <param name="pickAction">The button that takes the chosen program to its review.</param>
internal sealed class AgentStartDialogs(CliLaunchDialogs cli, Action<string> say,
    string pickAction = CliLaunchDialogs.ReviewLaunch) : IAgentStartDialogs
{
    public Task<bool> ConfirmAsync(string title, string message, string action) =>
        ConfirmationDialog.ShowAsync(cli.Owner, cli.Theme, title, message, action, ConfirmationKind.Neutral);

    public Task<CliCandidate?> PickExecutableAsync() => cli.PickAsync(pickAction);

    // The host chooses the arguments of an agent, so the review shows none to edit.
    public async Task<string?> ReviewAsync(CliApprovalSnapshot snapshot, string folder) =>
        (await RememberedApprovals.Open().ReviewAsync(snapshot,
            comparison => cli.ShowReviewAsync(snapshot, comparison, null, folder), say))?.WorkingDirectory;

    public async Task<string?> PickFolderAsync(string title, string? proposed = null)
    {
        var storage = cli.Owner.StorageProvider;
        if (proposed is null || !storage.CanPickFolder) return await cli.PickFolderAsync(title);
        using var start = await storage.TryGetFolderFromPathAsync(proposed);
        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title, AllowMultiple = false, SuggestedStartLocation = start
        });
        if (folders.Count == 0) return null;
        using var folder = folders[0];
        return folder.TryGetLocalPath();
    }
}
