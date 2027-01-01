using AL.Workspaces;

namespace AL.Desktop;

/// <summary>A saved session as a list shows it.</summary>
/// <param name="Screens">Screens of the open windows, or of the newest saved layout.</param>
/// <param name="Running">Terminals of those screens that the session host runs. Null while the host cannot say.</param>
/// <param name="LastUsed">When the newest layout was saved. Null when the session has none.</param>
internal sealed record SessionSummary(Guid Id, string Name, int Screens, int? Running, DateTimeOffset? LastUsed)
{
    internal string State => $"{Screens} {(Screens == 1 ? "screen" : "screens")} · " + Running switch
    {
        null => "state unknown",
        0 => "not running",
        { } running => $"{running} running"
    };

    internal static string DisplayName(WorkspaceCatalogEntry entry) =>
        entry.Name == $"Workspace {entry.WorkspaceId:D}" ? $"Session {entry.WorkspaceId.ToString("N")[..8]}" : entry.Name;
}
