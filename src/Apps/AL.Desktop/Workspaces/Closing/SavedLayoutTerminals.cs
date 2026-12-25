using System.Data.Common;
using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Terminals that the latest saved layout of a session holds, so that closing its window keeps them.</summary>
internal static class SavedLayoutTerminals
{
    /// <summary>Reads off the interface thread. Null when the saved sessions cannot be read.</summary>
    internal static async Task<IReadOnlySet<Guid>?> TryReadAsync(Guid generation, IReadOnlySet<Guid> open)
    {
        try { return await Task.Run(() => Read(generation, open)); }
        catch (Exception failure) when (failure is DbException or IOException or InvalidDataException or
            UnauthorizedAccessException or InvalidOperationException)
        {
            UiFailureReporter.Record(failure, "Saved sessions for terminals without a window");
            return null;
        }
    }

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
