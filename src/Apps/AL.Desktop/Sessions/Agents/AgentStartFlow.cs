using AL.Agents;
using AL.Discovery;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>What a start needs from its window and from the host.</summary>
internal interface IAgentStartSteps
{
    /// <summary>False when the window closes or its host changes. Nothing further happens then.</summary>
    bool Current { get; }
    void Say(string message);
    Task<AgentProfile?> FindProfileAsync(Guid id);
    Task<bool> SupportsAgentsAsync();
    Task<CliCandidate?> FindExecutableAsync(IAgentAdapter adapter);
    Task<CliCandidate?> ChooseExecutableAsync(IAgentAdapter adapter);
    Task<CliApprovalSnapshot?> PrepareAsync(CliCandidate candidate);
    Task<CliApprovalChange> CompareAsync(CliApprovalSnapshot snapshot);
    /// <summary>Returns the confirmed working folder, or null when the review was cancelled.</summary>
    Task<string?> ReviewAsync(CliApprovalSnapshot snapshot, string folder);
    Task<CliApproval?> ApproveAsync(CliApprovalSnapshot snapshot);
    /// <summary>What the project files of the working folder replace of the account's login.</summary>
    Task<AgentLoginSettings> ReadProjectSettingsAsync(IAgentAdapter adapter, string folder);
    Task<bool> ConfirmProjectSettingsAsync(IAgentAdapter adapter, AgentLoginSettings found);
    /// <summary>The folder of the current terminal, when AL knows it.</summary>
    Task<string?> KnownFolderAsync();
    Task<string?> ChooseFolderAsync(IAgentAdapter adapter);
    /// <summary>Returns null when the host could not be asked.</summary>
    Task<IReadOnlyList<SessionProfile>?> ReadSessionProfilesAsync();
    Task<bool> ConfirmSharedLoginAsync(IAgentAdapter adapter);
    Task<SessionInfo?> StartAsync(AgentLaunch launch, CliApproval approval, string folder);
    string? DefaultShell { get; }
    Task<SessionInfo?> StartShellAsync(Guid profileId, string shell, string? folder);
}

/// <summary>Decides whether and how an agent or a shell with an account starts. One start at a time.</summary>
internal sealed class AgentStartFlow(AgentCatalog? catalog = null)
{
    private readonly AgentCatalog catalog = catalog ?? AgentCatalog.BuiltIn;
    internal bool Busy { get; private set; }

    internal Task<SessionInfo?> StartAgentAsync(AgentLaunch launch, IAgentStartSteps steps) =>
        RunAsync(steps, () => AgentAsync(launch, steps));

    internal Task<SessionInfo?> StartShellAsync(Guid profileId, IAgentStartSteps steps) =>
        RunAsync(steps, () => ShellAsync(profileId, steps));

    private async Task<SessionInfo?> RunAsync(IAgentStartSteps steps, Func<Task<SessionInfo?>> start)
    {
        if (Busy || !steps.Current) return null;
        Busy = true;
        try { return await start(); }
        catch (Exception failure)
        {
            if (steps.Current)
                steps.Say(failure is InvalidDataException or NotSupportedException
                    ? "The agent profiles could not be read. Check Settings."
                    : $"The agent could not start. {failure.Message}");
            return null;
        }
        finally { Busy = false; }
    }

    private async Task<(AgentProfile Profile, IAgentAdapter Adapter)?> AccountAsync(Guid profileId, IAgentStartSteps steps)
    {
        var profile = await steps.FindProfileAsync(profileId);
        if (!steps.Current) return null;
        if (profile is null) return Refuse("This agent profile no longer exists.");
        if (catalog.Find(profile.AdapterId) is not { } adapter) return Refuse("This agent is not supported.");
        if (profile.Account is ConfigDirectoryAccount account &&
            !await Task.Run(() => AgentProfileDirectory.IsAvailable(account.Directory)))
            return steps.Current ? Refuse("The profile folder is unavailable.") : null;
        var supported = await steps.SupportsAgentsAsync();
        if (!steps.Current) return null;
        return supported ? (profile, adapter) : Refuse("This session host cannot start agents with a profile.");

        (AgentProfile, IAgentAdapter)? Refuse(string message)
        {
            steps.Say(message);
            return null;
        }
    }

    private async Task<SessionInfo?> AgentAsync(AgentLaunch launch, IAgentStartSteps steps)
    {
        if (await AccountAsync(launch.ProfileId, steps) is not var (profile, adapter)) return null;
        if (launch.Folder is not null && !RecoveryFolder.IsAvailable(launch.Folder))
        {
            steps.Say($"The working folder is unavailable: {launch.Folder}");
            return null;
        }

        var candidate = await steps.FindExecutableAsync(adapter);
        if (!steps.Current) return null;
        if (candidate is null)
        {
            var chosen = await steps.ChooseExecutableAsync(adapter);
            if (!steps.Current) return null;
            if (chosen is null) return Stop($"{adapter.DisplayName} was not found. Nothing was started.");
            candidate = await Task.Run(() => AgentExecutables.ForAdapter(adapter, chosen.FullPath));
            if (!steps.Current) return null;
            if (candidate is null)
                return Stop($"Choose {adapter.ExecutableName}.exe or its package wrapper. Nothing was started.");
        }

        // Signing in does not depend on a project, so it asks for no folder.
        var folder = launch.Folder ?? (launch.Start == AgentStartMode.SignIn && profile.Account is ConfigDirectoryAccount own
            ? own.Directory : launch.AskFolder ? null : await steps.KnownFolderAsync());
        if (!steps.Current) return null;
        folder ??= await steps.ChooseFolderAsync(adapter);
        if (!steps.Current) return null;
        if (folder is null) return Stop("No working folder was chosen. Nothing was started.");
        if (!RecoveryFolder.IsAvailable(folder)) return Stop($"The working folder is unavailable: {folder}");

        var snapshot = await steps.PrepareAsync(candidate);
        if (!steps.Current) return null;
        if (snapshot is null) return Stop("The executable is unavailable or changed. Nothing was started.");
        var change = await steps.CompareAsync(snapshot);
        if (!steps.Current) return null;
        if (change != CliApprovalChange.Unchanged)
        {
            var confirmed = await steps.ReviewAsync(snapshot, folder);
            if (!steps.Current) return null;
            if (confirmed is null) return Stop("Agent launch cancelled.");
            folder = confirmed;
            if (!RecoveryFolder.IsAvailable(folder)) return Stop($"The working folder is unavailable: {folder}");
        }

        // Signing in does not depend on a project.
        if (launch.Start != AgentStartMode.SignIn && !await MayUseProjectAsync(adapter, folder, steps)) return null;
        if (!await MayUseLoginAsync(profile, adapter, steps)) return null;

        var approval = await steps.ApproveAsync(snapshot);
        if (!steps.Current) return null;
        if (approval is null) return Stop("The executable or its provenance changed. Review it again.");
        var started = await steps.StartAsync(launch, approval, folder);
        // A failed start already has the host's message.
        if (started is not null && steps.Current)
            steps.Say($"Started {adapter.DisplayName} · {profile.Name} in {folder}");
        return started;

        SessionInfo? Stop(string message)
        {
            steps.Say(message);
            return null;
        }
    }

    private static async Task<bool> MayUseProjectAsync(IAgentAdapter adapter, string folder, IAgentStartSteps steps)
    {
        var found = await steps.ReadProjectSettingsAsync(adapter, folder);
        if (!steps.Current) return false;
        if (found is { Unreadable: false, Overrides.Count: 0 }) return true;
        var proceed = await steps.ConfirmProjectSettingsAsync(adapter, found);
        if (!steps.Current) return false;
        if (!proceed) steps.Say("Launch cancelled.");
        return proceed;
    }

    // Asked right before the start: another window or client may have started one meanwhile.
    private static async Task<bool> MayUseLoginAsync(AgentProfile profile, IAgentAdapter adapter, IAgentStartSteps steps)
    {
        if (adapter.ProcessesCanShareLogin) return true;
        var live = await steps.ReadSessionProfilesAsync();
        if (!steps.Current) return false;
        if (live is null)
        {
            steps.Say("Could not check which accounts are in use. Nothing was started.");
            return false;
        }
        if (live.All(session => session.ProfileId != profile.Id)) return true;
        var proceed = await steps.ConfirmSharedLoginAsync(adapter);
        if (!steps.Current) return false;
        if (!proceed) steps.Say("Launch cancelled.");
        return proceed;
    }

    private async Task<SessionInfo?> ShellAsync(Guid profileId, IAgentStartSteps steps)
    {
        if (await AccountAsync(profileId, steps) is not var (profile, adapter)) return null;
        if (steps.DefaultShell is not { } shell)
        {
            steps.Say("No shell is available on this host.");
            return null;
        }
        if (ShellSelection.AccountRefusal(shell) is { } unsupported)
        {
            steps.Say(unsupported);
            return null;
        }
        var folder = await steps.KnownFolderAsync();
        if (!steps.Current) return null;
        // The user runs the agent in this shell, so it counts as another process on the login.
        if (!await MayUseLoginAsync(profile, adapter, steps)) return null;
        var started = await steps.StartShellAsync(profile.Id, shell, folder);
        if (started is not null && steps.Current)
            steps.Say($"Opened {AgentPaneTitle.ShellLabel(shell)} with {adapter.DisplayName} · {profile.Name}" +
                (folder is null ? "" : $" in {folder}"));
        return started;
    }
}
