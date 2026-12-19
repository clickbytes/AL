namespace AL.Workspaces;

// The desktop supplies a protected payload. The workspace database never interprets it.
public sealed class WorkspaceRecoveryStore(string path)
{
    private readonly WorkspaceDatabase database = new(path);

    public byte[]? Load(Guid id)
    {
        using var db = database.Open(writable: false);
        if (db is null) return null;
        using var tx = db.BeginTransaction(deferred: true);
        WorkspaceDatabase.RequireSupportedVersion(WorkspaceDatabase.ReadVersion(db, tx));
        using var command = db.CreateCommand();
        command.Transaction = tx;
        command.CommandText = "SELECT 1 FROM sqlite_schema WHERE type='table' AND name='workspace_recovery'";
        if (command.ExecuteScalar() is null) return null;
        command.CommandText = "SELECT CASE WHEN length(payload) <= 32768 THEN payload ELSE 0 END FROM workspace_recovery WHERE workspace_id=$id";
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        return command.ExecuteScalar() switch
        {
            null => null,
            byte[] data => data,
            _ => throw new InvalidDataException("Invalid recovery settings.")
        };
    }

    public void Save(Guid id, byte[]? payload, string? initialName)
    {
        if (id == Guid.Empty || payload is { Length: 0 or > 32768 })
            throw new ArgumentException("Invalid recovery settings.");
        using var db = database.Open(writable: true)!;
        using var tx = db.BeginTransaction(deferred: false);
        WorkspaceDatabase.Migrate(db, tx);
        if (payload is not null) WorkspaceCatalogStore.EnsureEntry(db, tx, id, initialName);
        using var command = db.CreateCommand();
        command.Transaction = tx;
        command.CommandText = "CREATE TABLE IF NOT EXISTS workspace_recovery (workspace_id TEXT PRIMARY KEY, payload BLOB NOT NULL) STRICT";
        command.ExecuteNonQuery();
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        command.CommandText = "DELETE FROM workspace_recovery WHERE workspace_id=$id";
        if (payload is not null)
        {
            command.Parameters.AddWithValue("$payload", payload);
            command.CommandText = "INSERT OR REPLACE INTO workspace_recovery VALUES ($id,$payload)";
        }
        command.ExecuteNonQuery();
        tx.Commit();
    }
}
