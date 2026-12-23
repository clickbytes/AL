using AL.Agents;
using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

// Launch only the reviewed profile and folder, on the pane's account when it had one. Never send saved commands.
internal static class SavedProfileLauncher
{
    internal const string AgentsStartOneByOne =
        "Agents are started one by one. Choose a conversation or start a new one from the pane menu.";

    /// <summary>Why the account cannot be used now, or null.</summary>
    internal static async Task<string?> AccountRefusalAsync(Guid account, Func<IReadOnlyList<AgentProfile>>? accounts = null)
    {
        accounts ??= () => AgentProfileStore.OpenDefault().List();
        try
        {
            return await Task.Run(() => RecoveryAccounts.Refusal(null, account, accounts(), AgentProfileDirectory.IsAvailable));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException)
        {
            return "Cannot read the agent accounts. Nothing was started.";
        }
    }

    internal static async Task<WorkspaceSessionLink?> StartAsync(WorkspacePaneSnapshot saved, string folder,
        string? domain, Guid generation, Func<bool> confirmed, ScreenProfileRecovery recovery, Action<string> report,
        Func<SessionController>? open = null, Func<IReadOnlyList<AgentProfile>>? accounts = null)
    {
        await using var creator = open?.Invoke() ?? new SessionController();
        await creator.StartAsync();
        if (!creator.Connected || creator.Generation != generation || !confirmed()) return null;
        if (saved is { ProfileId: "generic", AgentProfileId: not null })
        {
            report(AgentsStartOneByOne);
            return null;
        }
        if (saved.ProfileId == "generic" || !creator.Shells.Contains(saved.ProfileId))
        {
            report("The saved profile is unavailable. Use the profile menu to choose another shell.");
            return null;
        }
        if (folder.Length > 0 && !RecoveryFolder.IsAvailable(folder))
        {
            report("Recovery folder unavailable. Review session recovery settings.");
            return null;
        }
        if (saved.AgentProfileId is { } wanted)
        {
            if (await AccountRefusalAsync(wanted, accounts) is { } refusal)
            {
                report(refusal);
                return null;
            }
            if (!confirmed()) return null;
        }
        if (saved.Session is { } source) recovery.RecordAttempt(generation, source);
        if (saved.AgentProfileId is { } account)
        {
            // An older host refuses this. There is no start without the account.
            if (await creator.CreateAgentShellAsync(account, saved.ProfileId, folder.Length > 0 ? folder : null,
                (80, 24), domain) is { } started)
                AgentSessionProfiles.Shared.Remember(started.Id, account);
        }
        else if (folder.Length > 0) await creator.CreateInFolderAsync(saved.ProfileId, (80, 24), folder, domain);
        else if (domain is not null) await creator.CreateInDomainAsync(saved.ProfileId, (80, 24), domain);
        else await creator.CreateAsync(saved.ProfileId, (80, 24));
        if (creator.Current is not { Exited: false } session)
        {
            report(creator.Message);
            return null;
        }
        await creator.DetachAsync();
        return new WorkspaceSessionLink(generation, session.Id);
    }
}
