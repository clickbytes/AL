using AL.Workspaces;

namespace AL.Desktop;

/// <summary>The stores of this process, for callers that are not given the set of their services. Any thread.</summary>
internal static class WorkspaceStorage
{
    private static WorkspaceStores Stores => WorkspaceStores.OfProcess();

    internal static WorkspaceSnapshotStore Open() => Stores.Open();
    internal static WorkspaceCatalogStore Catalog() => Stores.Catalog();
    internal static WorkspaceBudgetStore Budgets() => Stores.Budgets();
    internal static WorkspaceRecoveryStore Recovery() => Stores.Recovery();

    internal static TerminalArchiveStore Archives() => Stores.Archives();

    internal static TerminalArchiveStore Folders() => Stores.Folders();

    internal static string StartupMarker() => Stores.StartupMarker();
    internal static string LastWorkspacePath() => Stores.LastWorkspacePath();

    internal static WorkspaceProjectStore Projects() => Stores.Projects();
    internal static WorkspaceProjectFolderStore ProjectFolders() => Stores.ProjectFolders();
    internal static AgentRunWorkspaceStore RunWorkspaces() => Stores.RunWorkspaces();
}
