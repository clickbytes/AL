using Microsoft.Data.Sqlite;

namespace AL.Workspaces;

// The caller owns the transaction so a failed insert rolls back migration as well.
internal static class WorkspaceMigrations
{
    internal const int Version = 3;

    internal static long ReadVersion(SqliteConnection db, SqliteTransaction? transaction = null)
    {
        using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "PRAGMA user_version";
        return (long)command.ExecuteScalar()!;
    }

    internal static void Migrate(SqliteConnection db, SqliteTransaction transaction)
    {
        long version = ReadVersion(db, transaction);
        RequireSupportedVersion(version);
        if (version == Version) return;

        using var step = db.CreateCommand();
        step.Transaction = transaction;
        if (version == 0)
        {
            step.CommandText = """
                CREATE TABLE workspace_snapshots (
                    id TEXT NOT NULL PRIMARY KEY,
                    workspace_id TEXT NOT NULL,
                    created_utc_ticks INTEGER NOT NULL,
                    name TEXT,
                    kind INTEGER NOT NULL,
                    schema_version INTEGER NOT NULL,
                    payload BLOB NOT NULL
                ) STRICT;
                """;
            step.ExecuteNonQuery();
        }
        if (version < 2)
        {
            step.CommandText = """
                CREATE INDEX workspace_snapshots_latest ON workspace_snapshots(workspace_id, created_utc_ticks DESC, id DESC);
                """;
            step.ExecuteNonQuery();
        }
        step.CommandText = """
            CREATE TABLE workspace_catalog (workspace_id TEXT NOT NULL PRIMARY KEY, name TEXT NOT NULL) STRICT;
            INSERT INTO workspace_catalog (workspace_id, name)
                SELECT DISTINCT workspace_id, 'Workspace ' || workspace_id FROM workspace_snapshots;
            PRAGMA user_version = 3;
            """;
        step.ExecuteNonQuery();
    }

    internal static void RequireSupportedVersion(long version)
    {
        if (version is < 0 or > Version)
            throw new InvalidDataException($"Unsupported workspace database schema version {version}.");
    }
}
