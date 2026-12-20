namespace AL.Desktop;

public sealed record WorkspaceMarker(string Id, string Label, string Emoji, string MonochromeFallback);

/// <summary>Stable marker presets stored in workspace snapshots.</summary>
public static class WorkspaceMarkerCatalog
{
    public static IReadOnlyList<WorkspaceMarker> All { get; } = Array.AsReadOnly<WorkspaceMarker>(
    [
        new("tests", "Tests", "🧪", "T"),
        new("package", "Package", "📦", "P"),
        new("logs", "Logs", "📋", "L")
    ]);

    public static WorkspaceMarker? Find(string? id) =>
        id is null ? null : All.FirstOrDefault(marker => StringComparer.Ordinal.Equals(marker.Id, id));

    public static WorkspaceMarker Resolve(string? id) => Find(id) ?? new WorkspaceMarker("", "", "", "•");
}
