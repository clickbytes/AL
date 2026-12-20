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

    public bool DeleteSavedSession(WorkspaceCatalogEntry expected)
    {
        if (!database.Exists) return false;
        using var db = database.Open(writable: true)!;
        using var transaction = db.BeginTransaction(deferred: false);
        WorkspaceDatabase.Migrate(db, transaction);
        using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.Parameters.AddWithValue("$workspace", expected.WorkspaceId.ToString("D"));
        command.Parameters.AddWithValue("$name", expected.Name);
        command.CommandText = "DELETE FROM workspace_catalog WHERE workspace_id=$workspace AND name=$name";
        if (command.ExecuteNonQuery() != 1) return false;
        command.CommandText = "DELETE FROM workspace_snapshots WHERE workspace_id=$workspace";
        command.ExecuteNonQuery();
        transaction.Commit();
        return true;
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
