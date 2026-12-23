using Microsoft.Data.Sqlite;

namespace AL.Workspaces;

/// <summary>The AL session each agent run was started in. A run has the ID of its terminal.</summary>
public sealed class AgentRunWorkspaceStore(string path)
{
    private readonly WorkspaceDatabase database = new(path);

    public IReadOnlyDictionary<Guid, Guid> Load()
    {
        using var db = database.Open(writable: false);
        if (db is null) return new Dictionary<Guid, Guid>();
        using var tx = db.BeginTransaction(deferred: true);
        WorkspaceDatabase.RequireSupportedVersion(WorkspaceDatabase.ReadVersion(db, tx));
        return Read(db, tx);
    }

    public void Assign(Guid run, Guid workspace)
    {
        if (run == Guid.Empty || workspace == Guid.Empty) throw new ArgumentException("A run and a workspace are needed.");
        using var db = database.Open(writable: true)!;
        using var tx = db.BeginTransaction(deferred: false);
        WorkspaceDatabase.Migrate(db, tx);
        using var command = db.CreateCommand();
        command.Transaction = tx;
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS agent_run_workspaces (run_id TEXT PRIMARY KEY, workspace_id TEXT NOT NULL) STRICT;
            CREATE TRIGGER IF NOT EXISTS remove_agent_run_workspace AFTER DELETE ON workspace_catalog BEGIN
                DELETE FROM agent_run_workspaces WHERE workspace_id=OLD.workspace_id;
            END;
            INSERT OR REPLACE INTO agent_run_workspaces VALUES ($run,$workspace);
            """;
        command.Parameters.AddWithValue("$run", run.ToString("D"));
        command.Parameters.AddWithValue("$workspace", workspace.ToString("D"));
        command.ExecuteNonQuery();
        tx.Commit();
    }

    /// <summary>Removes the rows of these runs and no others: a row that was written meanwhile stays.</summary>
    public void Remove(IReadOnlySet<Guid> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        // Nothing to clean up leaves the database untouched.
        if (!Load().Keys.Any(runs.Contains)) return;
        using var db = database.Open(writable: true)!;
        using var tx = db.BeginTransaction(deferred: false);
        WorkspaceDatabase.Migrate(db, tx);
        foreach (var run in Read(db, tx).Keys.Where(runs.Contains))
        {
            using var command = db.CreateCommand();
            command.Transaction = tx;
            command.CommandText = "DELETE FROM agent_run_workspaces WHERE run_id=$run";
            command.Parameters.AddWithValue("$run", run.ToString("D"));
            command.ExecuteNonQuery();
        }
        tx.Commit();
    }

    private static Dictionary<Guid, Guid> Read(SqliteConnection db, SqliteTransaction tx)
    {
        var rows = new Dictionary<Guid, Guid>();
        using var command = db.CreateCommand();
        command.Transaction = tx;
        command.CommandText = "SELECT 1 FROM sqlite_schema WHERE type='table' AND name='agent_run_workspaces'";
        if (command.ExecuteScalar() is null) return rows;
        command.CommandText = "SELECT run_id,workspace_id FROM agent_run_workspaces";
        using var reader = command.ExecuteReader();
        while (reader.Read())
            if (Guid.TryParse(reader.GetString(0), out var run) && Guid.TryParse(reader.GetString(1), out var workspace))
                rows[run] = workspace;
        return rows;
    }
}
