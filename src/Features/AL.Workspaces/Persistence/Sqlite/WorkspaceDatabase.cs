using Microsoft.Data.Sqlite;

namespace AL.Workspaces;

internal sealed class WorkspaceDatabase
{
    private readonly string path;

    internal WorkspaceDatabase(string databasePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        path = Path.GetFullPath(databasePath);
    }

    internal bool Exists => File.Exists(path);

    internal SqliteConnection? Open(bool writable)
    {
        if (!writable && !Exists) return null;
        WorkspaceSqliteProvider.EnsureInitialized();
        var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = writable ? SqliteOpenMode.ReadWriteCreate : SqliteOpenMode.ReadOnly,
            Pooling = false,
            DefaultTimeout = 2
        }.ToString());
        try
        {
            db.Open();
            WorkspaceSchema.RequireSupportedVersion(ReadVersion(db));
            return db;
        }
        catch { db.Dispose(); throw; }
    }

    internal static long ReadVersion(SqliteConnection db, SqliteTransaction? transaction = null) =>
        WorkspaceSchema.ReadVersion(db, transaction);

    internal static void Prepare(SqliteConnection db, SqliteTransaction transaction) =>
        WorkspaceSchema.Create(db, transaction);
}
