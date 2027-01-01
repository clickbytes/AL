using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Moves project storage I/O off the UI thread and distributes committed changes to open windows.</summary>
internal sealed class ProjectUpdates(ProjectMembership membership, IWindowLife life, IActivity activity, INotices notices,
    Func<IEnumerable<ProjectMembership>> windows, Func<Exception, bool> expected)
{
    private Task? pending;

    internal Task RefreshProjectsAsync() => pending is { IsCompleted: false } ? pending : pending = LoadAsync();

    // A previous refresh may have started before this session was assigned, or before the folder was cleared.
    internal async Task ReloadAfterChangeAsync()
    {
        if (pending is { IsCompleted: false } earlier) await earlier;
        await RefreshProjectsAsync();
    }

    private async Task LoadAsync()
    {
        if (life.Ending) return;
        try
        {
            var revision = membership.Revision;
            var (catalog, folders) = await Task.Run(() => (WorkspaceStorage.Projects().Load(), ProjectFolders.Load()));
            membership.Loaded(revision, catalog, folders);
        }
        catch (Exception failure) when (AgentHistorySource.Expected(failure) || expected(failure))
        {
            if (!life.Ending) notices.Post($"Could not load projects. {failure.Message}", NoticeSeverity.Failure);
        }
    }

    internal async Task<bool> ChangeProjectsAsync(Action<WorkspaceProjectStore> change)
    {
        if (life.Ending) return false;
        try
        {
            using var saving = activity.Begin("Saving project…");
            var updated = await Task.Run(() =>
            {
                var store = WorkspaceStorage.Projects();
                change(store);
                return store.Load();
            });
            foreach (var target in windows()) target.Changed(updated);
            return true;
        }
        catch (Exception failure) when (expected(failure) || failure is ArgumentException)
        {
            if (!life.Ending) notices.Post($"Could not update projects. {failure.Message}", NoticeSeverity.Failure);
            return false;
        }
    }

    internal void FoldersChanged(IReadOnlyDictionary<Guid, string> folders)
    {
        foreach (var target in windows()) target.FoldersChanged(folders);
    }
}
