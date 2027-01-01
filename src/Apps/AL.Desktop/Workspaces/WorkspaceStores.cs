using AL.Workspaces;

namespace AL.Desktop;

/// <summary>
/// The stores of the saved sessions below one folder, which is created when a store first needs it. Any thread.
/// </summary>
internal sealed class WorkspaceStores
{
    private readonly Func<string> folder;

    internal WorkspaceStores(string root) : this(() => root) { }

    /// <param name="folder">Asked at each use: a check moves the folder of the process while it runs.</param>
    private WorkspaceStores(Func<string> folder) => this.folder = folder;

    /// <summary>The folder of the user, or of the test run that AL_SESSION_INSTANCE names.</summary>
    internal static WorkspaceStores OfProcess() => new(() => DesktopDataFolder.Resolve("Workspaces",
        "AL-workspace-tests", "The session data folder is unavailable.", out _));

    internal WorkspaceSnapshotStore Open() => new(DatabasePath());
    internal WorkspaceCatalogStore Catalog() => new(DatabasePath());
    internal WorkspaceBudgetStore Budgets() => new(DatabasePath());
    internal WorkspaceRecoveryStore Recovery() => new(DatabasePath());
    internal TerminalArchiveStore Archives() => new(Path.Combine(Root(), "Archives"));
    internal TerminalArchiveStore Folders() => new(Path.Combine(Root(), "Folders"), retentionDays: 30, capacity: 128);
    internal string StartupMarker() => Path.Combine(Root(), "start-empty");
    internal string LastWorkspacePath() => Path.Combine(Root(), "last-workspace");
    internal WorkspaceProjectStore Projects() => new(DatabasePath());
    internal WorkspaceProjectFolderStore ProjectFolders() => new(DatabasePath());
    internal AgentRunWorkspaceStore RunWorkspaces() => new(DatabasePath());

    internal string DatabasePath() => Path.Combine(Root(), "workspaces.db");

    private string Root()
    {
        var root = folder();
        Directory.CreateDirectory(root);
        return root;
    }
}
