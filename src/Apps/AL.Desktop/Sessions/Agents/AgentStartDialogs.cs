using AL.Discovery;

namespace AL.Desktop;

/// <summary>The questions of a start. Each answers null or false when the user cancels.</summary>
internal interface IAgentStartDialogs
{
    Task<bool> ConfirmAsync(string title, string message, string action);
    Task<CliCandidate?> PickExecutableAsync();
    /// <summary>Returns the confirmed working folder.</summary>
    Task<string?> ReviewAsync(CliApprovalSnapshot snapshot, string folder);
    Task<string?> PickFolderAsync(string title);
}

internal sealed class AgentStartDialogs(CliLaunchDialogs cli, Action<string> say) : IAgentStartDialogs
{
    public Task<bool> ConfirmAsync(string title, string message, string action) =>
        ConfirmationDialog.ShowAsync(cli.Owner, cli.Theme, title, message, action, ConfirmationKind.Neutral);

    public Task<CliCandidate?> PickExecutableAsync() => cli.PickAsync();

    // The host chooses the arguments of an agent, so the review shows none to edit.
    public async Task<string?> ReviewAsync(CliApprovalSnapshot snapshot, string folder) =>
        (await RememberedApprovals.Open().ReviewAsync(snapshot,
            comparison => cli.ShowReviewAsync(snapshot, comparison, null, folder), say))?.WorkingDirectory;

    public Task<string?> PickFolderAsync(string title) => cli.PickFolderAsync(title);
}
