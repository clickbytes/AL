namespace AL.Desktop;

/// <param name="Name">The name on the tab and on the Explorer link.</param>
internal sealed record ToolPageEntry(string Name, WorkspaceIcon Icon);

/// <summary>The tool pages, in the order that the tabs and the Explorer links show them.</summary>
internal static class ToolPageCatalog
{
    internal static IReadOnlyList<ToolPageEntry> All { get; } =
    [
        new(WorkspaceToolHost.HomePage, WorkspaceIcon.Home),
        new("Sessions", WorkspaceIcon.Sessions),
        new(TerminalWindow.AgentHistoryPage, WorkspaceIcon.History),
        new("Resources", WorkspaceIcon.Resources),
        new("Connections", WorkspaceIcon.Plug),
        new("Settings", WorkspaceIcon.Settings)
    ];

    internal static IEnumerable<ToolPageEntry> ExplorerLinks =>
        All.Append(new ToolPageEntry(TerminalWindow.FilesPage, WorkspaceIcon.FolderOpen));
}
