using AL.Discovery;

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
        cli.Dialogs.ConfirmAsync(title, message, action, ConfirmationKind.Neutral);

    public Task<CliCandidate?> PickExecutableAsync() => cli.PickAsync(pickAction);

    // The host chooses the arguments of an agent, so the review shows none to edit.
    public async Task<string?> ReviewAsync(CliApprovalSnapshot snapshot, string folder) =>
        (await RememberedApprovals.Open().ReviewAsync(snapshot,
            comparison => cli.ShowReviewAsync(snapshot, comparison, null, folder), say))?.WorkingDirectory;

    public Task<string?> PickFolderAsync(string title, string? proposed = null) =>
        cli.Dialogs.PickFolderAsync(title, proposed);
}
