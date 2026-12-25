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
        SessionReport said, Func<SessionController>? open = null, Func<IReadOnlyList<AgentProfile>>? accounts = null,
        ShellStarter? starter = null)
    {
        await using var creator = open?.Invoke() ?? new SessionController();
        using var reports = new ForwardedReports(creator, said);
        await creator.StartAsync();
        if (!creator.Connected || creator.Generation != generation || !confirmed()) return null;
        if (saved is { ProfileId: "generic", AgentProfileId: not null })
        {
            report(AgentsStartOneByOne);
            return null;
        }
        if (saved.ProfileId == "generic")
        {
            report("The saved profile is unavailable. Use the profile menu to choose another shell.");
            return null;
        }
        if (!ShellSelection.CanStart(saved.ProfileId, creator.Shells))
        {
            report(ShellSelection.Missing(saved.ProfileId));
            return null;
        }
        if (saved.AgentProfileId is not null && ShellSelection.AccountRefusal(saved.ProfileId) is { } unsupported)
        {
            report(unsupported);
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
        var withdrawn = false;
        bool StillWanted()
        {
            if (!confirmed()) return !(withdrawn = true);
            if (saved.Session is { } source) recovery.RecordAttempt(generation, source);
            return true;
        }
        // A refused account starts nothing. There is no start without it.
        var started = await (starter ?? ShellStarter.BuiltInOnly).StartAsync(creator,
            new ShellStart(saved.ProfileId, folder, domain, saved.AgentProfileId), (80, 24), stillWanted: StillWanted);
        if (withdrawn) return null;
        if (started is not null && saved.AgentProfileId is { } account)
            AgentSessionProfiles.Shared.Remember(started.Id, account);
        if (started is null)
        {
            report(creator.Message);
            return null;
        }
        // One that has ended already is linked too: the pane then says how.
        await creator.DetachAsync();
        return new WorkspaceSessionLink(generation, started.Id);
    }
}
