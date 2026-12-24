using Microsoft.Data.Sqlite;

namespace AL.Workspaces;

// The stores create their own tables when they first write. The caller owns the transaction,
// so a failed first write leaves an empty file.
internal static class WorkspaceSchema
{
    internal const int Version = 3;

    internal static long ReadVersion(SqliteConnection db, SqliteTransaction? transaction = null)
    {
        using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "PRAGMA user_version";
        return (long)command.ExecuteScalar()!;
    }

    internal static void Create(SqliteConnection db, SqliteTransaction transaction)
    {
        // Another process can have created it since this connection was opened.
        long version = ReadVersion(db, transaction);
        RequireSupportedVersion(version);
        if (version == Version) return;

        using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            CREATE TABLE workspace_snapshots (
                id TEXT NOT NULL PRIMARY KEY,
                workspace_id TEXT NOT NULL,
                created_utc_ticks INTEGER NOT NULL,
                name TEXT,
                kind INTEGER NOT NULL,
                schema_version INTEGER NOT NULL,
                payload BLOB NOT NULL
            ) STRICT;
            CREATE INDEX workspace_snapshots_latest ON workspace_snapshots(workspace_id, created_utc_ticks DESC, id DESC);
            CREATE TABLE workspace_catalog (workspace_id TEXT NOT NULL PRIMARY KEY, name TEXT NOT NULL) STRICT;
            PRAGMA user_version = 3;
            """;
        command.ExecuteNonQuery();
    }

    /// <summary>A file without a schema, or one of this format. Any other file stays as it is.</summary>
    internal static void RequireSupportedVersion(long version)
    {
        if (version != 0 && version != Version)
            throw new InvalidDataException(
                $"The saved workspaces have another format (version {version}). AL leaves the file unchanged.");
    }
}
