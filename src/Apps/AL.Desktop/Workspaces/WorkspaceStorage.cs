using AL.Workspaces;

namespace AL.Desktop;

internal static class WorkspaceStorage
{
    internal static readonly Guid LegacyWorkspaceId = new("62667c22-50d5-4c72-96f6-cd9ef69f1ee5");

    internal static WorkspaceSnapshotStore Open() => new(DatabasePath());
    internal static WorkspaceCatalogStore Catalog() => new(DatabasePath());
    internal static WorkspaceBudgetStore Budgets() => new(DatabasePath());
    internal static WorkspaceRecoveryStore Recovery() => new(DatabasePath());

    internal static TerminalArchiveStore Archives() =>
        new(Path.Combine(Path.GetDirectoryName(DatabasePath())!, "Archives"));

    internal static TerminalArchiveStore Folders() =>
        new(Path.Combine(Path.GetDirectoryName(DatabasePath())!, "Folders"), retentionDays: 30, capacity: 128);

    internal static string StartupMarker() => Path.Combine(WorkspaceRoot(out _), "start-empty");
    internal static string LastWorkspacePath() => Path.Combine(Path.GetDirectoryName(DatabasePath())!, "last-workspace");

    internal static WorkspaceProjectStore Projects() => new(DatabasePath());

    private static string DatabasePath()
    {
        var root = WorkspaceRoot(out var isolated);
        var folder = isolated ? root : CatalogFolder(root, AppContext.BaseDirectory);
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, "workspaces.db");
    }

    // The launcher keeps compatible Desktop binaries beside the same host.
    // Scope by installation so even a late save from an old window stays there.
    internal static string CatalogFolder(string root, string installation)
    {
        var directory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(installation));
        var legacy = Path.Combine(root, "legacy-runtime");
        if (File.Exists(legacy) &&
            directory.Equals(File.ReadAllText(legacy).Trim(), StringComparison.OrdinalIgnoreCase))
            return root;

        var bytes = System.Text.Encoding.UTF8.GetBytes(directory.ToUpperInvariant());
        var key = System.Security.Cryptography.SHA256.HashData(bytes);
        return Path.Combine(root, "Hosts", Convert.ToHexStringLower(key)[..24]);
    }

    private static string WorkspaceRoot(out bool isolated)
    {
        isolated = Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance)
            && instance != Guid.Empty;
        var folder = isolated
            ? Path.Combine(Path.GetTempPath(), "AL-workspace-tests", instance.ToString("N"))
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AL", "Workspaces");
        if (!Path.IsPathFullyQualified(folder))
            throw new InvalidOperationException("The workspace data folder is unavailable.");
        Directory.CreateDirectory(folder);
        return folder;
    }
}
