using AL.Workspaces;

namespace AL.Desktop;

/// <summary>A saved session as a list shows it.</summary>
/// <param name="Screens">Screens of the newest saved layout.</param>
/// <param name="Running">Terminals of that layout that the session host runs now.</param>
/// <param name="LastUsed">When that layout was saved. Null when the session has none.</param>
internal sealed record SessionSummary(Guid Id, string Name, int Screens, int Running, DateTimeOffset? LastUsed)
{
    internal static string DisplayName(WorkspaceCatalogEntry entry) =>
        entry.Name == $"Workspace {entry.WorkspaceId:D}" ? $"Session {entry.WorkspaceId.ToString("N")[..8]}" : entry.Name;
}
