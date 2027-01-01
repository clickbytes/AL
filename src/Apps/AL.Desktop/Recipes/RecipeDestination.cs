using AL.Workspaces;

namespace AL.Desktop;

/// <summary>The saved slots and services of one restored window.</summary>
internal sealed record RecipeDestination(IPanes Panes, IActivity Activity, INotices Notices, IWindowLife Life,
    Func<Guid, WorkspacePaneSnapshot?> Binding, Func<WorkspaceSnapshot?> Snapshot, Action InvalidateCpu,
    Func<Task> ReconcileCpu, RecipePaneStart Start, RecipeCommandOffer Offer);

internal sealed class RecipePaneStart(IPanes panes, IWindowLife life, ICommandRunner commands,
    Func<Guid, WorkspacePaneSnapshot?> binding, Func<AgentLaunch, Guid, Task<bool>> startAgent,
    Func<Guid, Guid, string, Task<bool>> startProfile)
{
    internal async Task<bool> OpenAsync(WorkspacePaneSnapshot pane, string folder)
    {
        if (life.Ending || !commands.Available || binding(pane.Id) != pane) return false;
        if (pane.ProfileId == "generic")
            return pane.AgentProfileId is Guid account &&
                await startAgent(new AgentLaunch(account, Folder: folder), pane.Id);
        var tab = panes.Layouts.FirstOrDefault(pair => pair.Value.Panes.Any(leaf => leaf.PaneId == pane.Id)).Key;
        if (tab == Guid.Empty) return false;
        return await startProfile(tab, pane.Id, folder);
    }
}
