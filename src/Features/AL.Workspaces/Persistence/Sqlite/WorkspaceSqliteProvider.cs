namespace AL.Workspaces;

internal static class WorkspaceSqliteProvider
{
    private static readonly Lazy<bool> Initialized = new(() =>
    {
        SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_e_sqlite3());
        return true;
    });

    internal static void EnsureInitialized() => _ = Initialized.Value;
}
