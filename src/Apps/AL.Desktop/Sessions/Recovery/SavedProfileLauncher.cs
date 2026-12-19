using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

// Launch only the reviewed profile and folder. Never send saved commands.
internal static class SavedProfileLauncher
{
    internal static async Task<WorkspaceSessionLink?> StartAsync(WorkspacePaneSnapshot saved, string folder,
        string? domain, Guid generation, Func<bool> confirmed, ScreenProfileRecovery recovery, Action<string> report)
    {
        await using var creator = new SessionController();
        await creator.StartAsync();
        if (!creator.Connected || creator.Generation != generation || !confirmed()) return null;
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
        if (saved.Session is { } source) recovery.RecordAttempt(generation, source);
        if (folder.Length > 0) await creator.CreateInFolderAsync(saved.ProfileId, (80, 24), folder, domain);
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
