using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Terminals that the latest saved layout of a session holds, so that closing its window keeps them.</summary>
internal static class SavedLayoutTerminals
{
    /// <param name="generation">The host whose terminals count. A layout of another host names other ones.</param>
    /// <param name="open">Sessions with an open window: what their windows show is newer than what was saved.</param>
    internal static IReadOnlySet<Guid> Read(Guid generation, IReadOnlySet<Guid> open)
    {
        var store = WorkspaceStorage.Open();
        return WorkspaceStorage.Catalog().List()
            .Where(entry => !open.Contains(entry.WorkspaceId))
            .SelectMany(entry => store.Latest(entry.WorkspaceId)?.Windows ?? [])
            .SelectMany(window => window.Tabs)
            .SelectMany(tab => tab.Root.EnumeratePanes())
            .Select(pane => pane.Session)
            .Where(link => link is not null && link.OwnerGeneration == generation)
            .Select(link => link!.SessionId)
            .ToHashSet();
    }
}
