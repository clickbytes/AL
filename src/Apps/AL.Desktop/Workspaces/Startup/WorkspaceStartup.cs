namespace AL.Desktop;

internal enum WorkspaceStartupAction { Disabled, NoHistory, Resume, Recover }

internal readonly record struct WorkspaceStartup(WorkspaceStartupAction Action, Guid? WorkspaceId)
{
    internal static WorkspaceStartup Resolve(bool enabled)
    {
        if (!enabled) return new(WorkspaceStartupAction.Disabled, null);
        var store = WorkspaceStorage.Open();
        var marker = LastWorkspaceMarker.Read(WorkspaceStorage.LastWorkspacePath());
        var latest = store.LastSavedWorkspace();
        var savedUtc = latest is Guid id && marker is { } remembered && remembered.WorkspaceId != id
            ? store.List(id, 1).FirstOrDefault()?.CreatedUtc : null;
        return Choose(latest, savedUtc, marker, workspace => store.Latest(workspace) is not null);
    }

    internal static WorkspaceStartup Choose(Guid? latest, DateTimeOffset? savedUtc,
        LastWorkspaceMarker? marker, Func<Guid, bool> hasLayout)
    {
        // Pick the workspace before checking its history. An unreadable layout must
        // never cause an unrelated workspace to open automatically.
        if (marker is { } remembered && (latest is null || savedUtc <= remembered.RememberedUtc))
            latest = remembered.WorkspaceId;
        if (latest is not Guid target) return new(WorkspaceStartupAction.NoHistory, null);
        return new(hasLayout(target) ? WorkspaceStartupAction.Resume : WorkspaceStartupAction.Recover, target);
    }
}
