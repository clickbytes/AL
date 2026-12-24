using AL.Workspaces;

namespace AL.Desktop;

internal static class WorkspaceStorage
{
    internal static WorkspaceSnapshotStore Open() => new(DatabasePath());
    internal static WorkspaceCatalogStore Catalog() => new(DatabasePath());
    internal static WorkspaceBudgetStore Budgets() => new(DatabasePath());
    internal static WorkspaceRecoveryStore Recovery() => new(DatabasePath());

    internal static TerminalArchiveStore Archives() =>
        new(Path.Combine(Path.GetDirectoryName(DatabasePath())!, "Archives"));

    internal static TerminalArchiveStore Folders() =>
        new(Path.Combine(Path.GetDirectoryName(DatabasePath())!, "Folders"), retentionDays: 30, capacity: 128);

    internal static string StartupMarker() => Path.Combine(WorkspaceRoot(), "start-empty");
    internal static string LastWorkspacePath() => Path.Combine(Path.GetDirectoryName(DatabasePath())!, "last-workspace");

    internal static WorkspaceProjectStore Projects() => new(DatabasePath());
    internal static WorkspaceProjectFolderStore ProjectFolders() => new(DatabasePath());
    internal static AgentRunWorkspaceStore RunWorkspaces() => new(DatabasePath());

    private static string DatabasePath() => Path.Combine(WorkspaceRoot(), "workspaces.db");

    private static string WorkspaceRoot()
    {
        var folder = DesktopDataFolder.Resolve("Workspaces", "AL-workspace-tests",
            "The workspace data folder is unavailable.", out _);
        Directory.CreateDirectory(folder);
        return folder;
    }
}
