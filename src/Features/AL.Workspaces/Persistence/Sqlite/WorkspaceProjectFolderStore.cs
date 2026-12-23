using Microsoft.Data.Sqlite;

namespace AL.Workspaces;

// The desktop supplies a protected payload. A table of its own leaves the project tables as older builds know them.
public sealed class WorkspaceProjectFolderStore(string path)
{
    private const int MaximumBytes = 32768;
    private readonly WorkspaceDatabase database = new(path);

    public IReadOnlyDictionary<Guid, byte[]> Load()
    {
        var folders = new Dictionary<Guid, byte[]>();
        using var db = database.Open(writable: false);
        if (db is null) return folders;
        using var tx = db.BeginTransaction(deferred: true);
        WorkspaceDatabase.RequireSupportedVersion(WorkspaceDatabase.ReadVersion(db, tx));
        using var command = db.CreateCommand();
        command.Transaction = tx;
        command.CommandText = "SELECT 1 FROM sqlite_schema WHERE type='table' AND name='workspace_project_folders'";
        if (command.ExecuteScalar() is null) return folders;
        command.CommandText = $"SELECT project_id,payload FROM workspace_project_folders WHERE length(payload) <= {MaximumBytes}";
        using var reader = command.ExecuteReader();
        while (reader.Read())
            if (Guid.TryParse(reader.GetString(0), out var project)) folders[project] = reader.GetFieldValue<byte[]>(1);
        return folders;
    }

    /// <summary>A null payload removes the folder. A project that no longer exists is refused.</summary>
    public void Save(Guid project, byte[]? payload)
    {
        if (project == Guid.Empty || payload is { Length: 0 or > MaximumBytes })
            throw new ArgumentException("Invalid project folder.");
        if (payload is null && !database.Exists) return;
        using var db = database.Open(writable: true)!;
        using var tx = db.BeginTransaction(deferred: false);
        WorkspaceDatabase.Migrate(db, tx);
        using var command = db.CreateCommand();
        command.Transaction = tx;
        command.CommandText = "SELECT 1 FROM sqlite_schema WHERE type='table' AND name='workspace_projects'";
        if (command.ExecuteScalar() is null)
        {
            if (payload is null) return;
            throw new InvalidOperationException("The selected project no longer exists.");
        }
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS workspace_project_folders (project_id TEXT PRIMARY KEY, payload BLOB NOT NULL) STRICT;
            CREATE TRIGGER IF NOT EXISTS remove_project_folder AFTER DELETE ON workspace_projects BEGIN
                DELETE FROM workspace_project_folders WHERE project_id=OLD.project_id;
            END;
            """;
        command.ExecuteNonQuery();
        command.Parameters.AddWithValue("$id", project.ToString("D"));
        if (payload is null)
        {
            command.CommandText = "DELETE FROM workspace_project_folders WHERE project_id=$id";
            command.ExecuteNonQuery();
        }
        else
        {
            command.Parameters.AddWithValue("$payload", payload);
            command.CommandText = """
                INSERT OR REPLACE INTO workspace_project_folders
                SELECT project_id,$payload FROM workspace_projects WHERE project_id=$id
                """;
            if (command.ExecuteNonQuery() != 1) throw new InvalidOperationException("The selected project no longer exists.");
        }
        tx.Commit();
    }
}
