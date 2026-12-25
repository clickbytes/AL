using AL.Workspaces;

namespace AL.Desktop;

/// <summary>
/// The names of the saved sessions as they were last read, so that the palette opens without reading storage.
/// </summary>
internal static class SavedSessionNames
{
    internal static IReadOnlyList<(Guid Id, string Name)> Current { get; private set; } = [];

    internal static IReadOnlyList<WorkspaceCatalogEntry> Remember(IReadOnlyList<WorkspaceCatalogEntry> entries)
    {
        Current = entries.Select(entry => (entry.WorkspaceId, SessionSummary.DisplayName(entry))).ToArray();
        return entries;
    }

    internal static Task ReadAsync() => Task.Run(() =>
    {
        try { Remember(WorkspaceStorage.Catalog().List()); }
        // A database of another format holds no names to offer. Whoever opens a saved session says why.
        catch (InvalidDataException) { }
    });
}
