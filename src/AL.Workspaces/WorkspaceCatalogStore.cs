using Microsoft.Data.Sqlite;

namespace AL.Workspaces;

public sealed record WorkspaceCatalogEntry(Guid WorkspaceId, string Name);

public sealed class WorkspaceCatalogStore(string databasePath)
{
    private readonly WorkspaceDatabase database = new(databasePath);

    public WorkspaceCatalogEntry Create(string name) => Create(Guid.NewGuid(), name);

    public WorkspaceCatalogEntry Create(Guid workspaceId, string name)
    {
        Validate(workspaceId, name);
        using var db = database.Open(writable: true)!;
        using var transaction = db.BeginTransaction(deferred: false);
        WorkspaceDatabase.Migrate(db, transaction);
        Insert(db, transaction, workspaceId, name, ifMissing: false);
        transaction.Commit();
        return new(workspaceId, name);
    }

    public IReadOnlyList<WorkspaceCatalogEntry> List() => Read(null);

    public WorkspaceCatalogEntry? Find(Guid workspaceId) => Read(workspaceId).SingleOrDefault();

    public void SetName(Guid workspaceId, string name)
    {
        Validate(workspaceId, name);
        using var db = database.Open(writable: true)!;
        using var transaction = db.BeginTransaction(deferred: false);
        WorkspaceDatabase.Migrate(db, transaction);
        using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO workspace_catalog (workspace_id,name) VALUES ($workspace,$name) " +
            "ON CONFLICT(workspace_id) DO UPDATE SET name=excluded.name";
        command.Parameters.AddWithValue("$workspace", workspaceId.ToString("D"));
        command.Parameters.AddWithValue("$name", name);
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    public bool Rename(Guid workspaceId, string name)
    {
        Validate(workspaceId, name);
        if (!database.Exists) return false;
        using var db = database.Open(writable: true)!;
        using var transaction = db.BeginTransaction(deferred: false);
        WorkspaceDatabase.Migrate(db, transaction);
        using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "UPDATE workspace_catalog SET name=$name WHERE workspace_id=$workspace";
        command.Parameters.AddWithValue("$workspace", workspaceId.ToString("D"));
        command.Parameters.AddWithValue("$name", name);
        bool updated = command.ExecuteNonQuery() != 0;
        transaction.Commit();
        return updated;
    }

    private IReadOnlyList<WorkspaceCatalogEntry> Read(Guid? workspaceId)
    {
        using var db = database.Open(writable: false);
        if (db is null) return [];
        using var transaction = db.BeginTransaction(deferred: true);
        long version = WorkspaceDatabase.ReadVersion(db, transaction);
        WorkspaceDatabase.RequireSupportedVersion(version);
        if (version == 0) return [];
        using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = (version < WorkspaceDatabase.Version
                ? "SELECT DISTINCT workspace_id, 'Workspace ' || workspace_id AS name FROM workspace_snapshots"
                : "SELECT workspace_id, name FROM workspace_catalog")
            + (workspaceId.HasValue ? " WHERE workspace_id=$workspace" : "")
            + " ORDER BY name COLLATE NOCASE,workspace_id";
        if (workspaceId is Guid id) command.Parameters.AddWithValue("$workspace", id.ToString("D"));
        using var reader = command.ExecuteReader();
        var entries = new List<WorkspaceCatalogEntry>();
        while (reader.Read())
            if (Guid.TryParse(reader.GetString(0), out var entryId) && entryId != Guid.Empty)
                entries.Add(new(entryId, reader.GetString(1)));
        return entries.AsReadOnly();
    }

    internal static void EnsureEntry(SqliteConnection db, SqliteTransaction transaction, Guid workspaceId, string? initialName)
    {
        if (initialName is not null) Validate(workspaceId, initialName);
        Insert(db, transaction, workspaceId, initialName ?? $"Workspace {workspaceId:D}", ifMissing: true);
    }

    private static void Insert(SqliteConnection db, SqliteTransaction transaction, Guid workspaceId, string name, bool ifMissing)
    {
        using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO workspace_catalog (workspace_id,name) VALUES ($workspace,$name)"
            + (ifMissing ? " ON CONFLICT(workspace_id) DO NOTHING" : "");
        command.Parameters.AddWithValue("$workspace", workspaceId.ToString("D"));
        command.Parameters.AddWithValue("$name", name);
        command.ExecuteNonQuery();
    }

    private static void Validate(Guid workspaceId, string name)
    {
        if (workspaceId == Guid.Empty) throw new ArgumentException("Expected a workspace ID.", nameof(workspaceId));
        if (string.IsNullOrWhiteSpace(name) || name.Length > WorkspaceSnapshot.MaximumNameLength || name.Any(char.IsControl))
            throw new ArgumentException("Invalid workspace name.", nameof(name));
    }
}

internal sealed class WorkspaceDatabase
{
    internal const int Version = 3;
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
        try { db.Open(); return db; }
        catch { db.Dispose(); throw; }
    }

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
