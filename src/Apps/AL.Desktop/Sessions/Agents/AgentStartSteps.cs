using AL.Agents;
using AL.Discovery;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>What the start steps cannot do without the window that asked.</summary>
internal interface IAgentStartWindow
{
    /// <inheritdoc cref="IAgentStartSteps.Current"/>
    bool Current { get; }
    void Say(string message, NoticeSeverity severity);
    Task<IReadOnlyList<SessionProfile>?> ReadSessionProfilesAsync();
    Task<string?> KnownFolderAsync();
    /// <inheritdoc cref="IAgentStartSteps.ChoseFolderBeforeAsync"/>
    Task<bool> ChoseFolderBeforeAsync(string folder) => Task.FromResult(false);
    /// <inheritdoc cref="IAgentStartSteps.LastRunFolderAsync"/>
    Task<string?> LastRunFolderAsync(Guid profileId) => AgentStartFolder.OfLastRunAsync(profileId);
    /// <summary>Creates the session and shows it. Null when the window has nothing to show.</summary>
    Task<SessionInfo?> LaunchAsync(Guid account, Func<SessionController, (int, int), Task<SessionInfo?>> create);
    /// <summary>Null in a window that opens no shells with an account.</summary>
    string? DefaultShell => null;
    Task<SessionInfo?> StartShellAsync(Guid profileId, string shell, string? folder) =>
        Task.FromResult<SessionInfo?>(null);
    /// <summary>The folder to propose when the user is asked for one, or null.</summary>
    Task<string?> ProposedFolderAsync() => Task.FromResult<string?>(null);
    /// <summary>An agent was created for this window. It must not fail.</summary>
    Task StartedAsync(Guid run) => Task.CompletedTask;
}

/// <summary>The start steps that are the same in every window.</summary>
internal sealed class AgentStartSteps(IAgentStartWindow window, IAgentStartDialogs dialogs, string? domain,
    Func<IAgentAdapter, CliCandidate?>? find = null) : IAgentStartSteps
{
    public bool Current => window.Current;
    public void Say(string message, NoticeSeverity severity) => window.Say(message, severity);

    public Task<AgentProfile?> FindProfileAsync(Guid id) => Task.Run(() => AgentProfileStore.OpenDefault().Find(id));

    public Task<CliCandidate?> FindExecutableAsync(IAgentAdapter adapter) => Task.Run(() => find is not null ? find(adapter) :
        AgentExecutables.Find(adapter, DiscoveryController.PathEntries(), DiscoveryController.PathExtensions(),
            RememberedApprovals.Open));

    public Task<CliCandidate?> ChooseExecutableAsync(IAgentAdapter adapter, string? unusable) =>
        ChooseProgramAsync(dialogs, adapter, unusable, () => Current);

    /// <summary>Asks for the program that was not found, or in place of one that can no longer run.</summary>
    internal static async Task<CliCandidate?> ChooseProgramAsync(IAgentStartDialogs dialogs, IAgentAdapter adapter,
        string? unusable, Func<bool> current)
    {
        var reason = unusable is null
            ? $"{adapter.DisplayName} was not found on PATH. Choose {adapter.ExecutableName}.exe for review."
            : $"The file that AL remembered can no longer run:\n{unusable}\nChoose another {adapter.ExecutableName}.exe for review.";
        if (!await dialogs.ConfirmAsync($"Locate {adapter.DisplayName}?", reason, "Choose executable") || !current())
            return null;
        return await dialogs.PickExecutableAsync();
    }

    public Task<CliApprovalSnapshot?> PrepareAsync(CliCandidate candidate) => Task.Run(() =>
        CliDiscovery.PrepareApproval(candidate, DiscoveryController.PathEntries(), DiscoveryController.PathExtensions()));

    public async Task<CliApprovalChange> CompareAsync(CliApprovalSnapshot snapshot) =>
        (await RememberedApprovals.Open().CompareAsync(snapshot)).Change;

    public Task<string?> ReviewAsync(CliApprovalSnapshot snapshot, string folder) => dialogs.ReviewAsync(snapshot, folder);

    public Task<CliApproval?> ApproveAsync(CliApprovalSnapshot snapshot) => Task.Run(() =>
        CliDiscovery.Approve(snapshot, DiscoveryController.PathEntries(), DiscoveryController.PathExtensions()));

    public async Task ReplaceRememberedAsync(string unusable, CliApprovalSnapshot approved) =>
        await RememberedApprovals.Open().ReplaceAsync(unusable, approved, message => Say(message, NoticeSeverity.Warning));

    public Task<AgentLoginSettings> ReadProjectSettingsAsync(IAgentAdapter adapter, string folder) =>
        Task.Run(() => AgentLoginSettings.ReadProject(adapter, folder));

    public Task<bool> ConfirmProjectSettingsAsync(IAgentAdapter adapter, AgentLoginSettings found)
    {
        var sentences = new List<string>();
        if (found.Overrides.Count > 0)
            sentences.Add($"{adapter.DisplayName} settings in this folder can replace or restrict the account's login: " +
                string.Join(", ", found.Overrides) + ".");
        if (found.Unreadable)
            sentences.Add($"Some {adapter.DisplayName} settings in this folder could not be checked.");
        sentences.Add("The agent may not use the sign-in of the account you chose.");
        sentences.Add("AL asks again when these settings change.");
        return dialogs.ConfirmAsync("Check project settings", string.Join(' ', sentences), "Start anyway");
    }

    public Task<bool> AcceptedProjectSettingsAsync(IAgentAdapter adapter, string folder, AgentLoginSettings found) =>
        Task.Run(() => AcceptedProjectSettings.Open().Covers(adapter.Id, folder, found));

    public Task RememberProjectSettingsAsync(IAgentAdapter adapter, string folder, AgentLoginSettings found) =>
        Task.Run(() => AcceptedProjectSettings.Open().Remember(adapter.Id, folder, found));

    public Task<string?> LastRunFolderAsync(Guid profileId) => window.LastRunFolderAsync(profileId);

    public Task<string?> KnownFolderAsync() => window.KnownFolderAsync();

    public Task<bool> ChoseFolderBeforeAsync(string folder) => window.ChoseFolderBeforeAsync(folder);

    public async Task<string?> ChooseFolderAsync(IAgentAdapter adapter, string? suggested = null)
    {
        var proposed = suggested ?? await window.ProposedFolderAsync();
        return Current
            ? await dialogs.PickFolderAsync($"Choose a working folder for {adapter.DisplayName}", proposed)
            : null;
    }

    public Task<IReadOnlyList<SessionProfile>?> ReadSessionProfilesAsync() => window.ReadSessionProfilesAsync();

    public Task<bool> ConfirmSharedLoginAsync(IAgentAdapter adapter) => dialogs.ConfirmAsync("Account already in use",
        $"A running terminal already uses this {adapter.DisplayName} account. If both refresh the sign-in at " +
        "the same time, both can lose it and you have to sign in again.", "Start anyway");

    public Task<SessionInfo?> StartAsync(AgentLaunch launch, CliApproval approval, string folder) =>
        window.LaunchAsync(launch.ProfileId, AgentRunRecords.Noting((owner, grid) => owner.CreateAgentAsync(
            launch.ProfileId, approval, launch.Start, launch.ConversationId, folder, grid, domain),
            launch.Start, window.StartedAsync));

    public string? DefaultShell => window.DefaultShell;

    public Task<SessionInfo?> StartShellAsync(Guid profileId, string shell, string? folder) =>
        window.StartShellAsync(profileId, shell, folder);
}
