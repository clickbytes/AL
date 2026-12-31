using Microsoft.Data.Sqlite;

namespace AL.Workspaces;

/// <summary>The AL session each agent run was started in. A run has the ID of its terminal.</summary>
public sealed class AgentRunWorkspaceStore(string path)
{
    private readonly WorkspaceDatabase database = new(path);

    public IReadOnlyDictionary<Guid, Guid> Load() => Load(projects: false);

    /// <summary>Only projects known on the first assignment of each run and still in the catalog.</summary>
    public IReadOnlyDictionary<Guid, Guid> LoadProjects() => Load(projects: true);

    private IReadOnlyDictionary<Guid, Guid> Load(bool projects)
    {
        using var db = database.Open(writable: false);
        if (db is null) return new Dictionary<Guid, Guid>();
        using var tx = db.BeginTransaction(deferred: true);
        return Read(db, tx, projects);
    }

    public void Assign(Guid run, Guid workspace)
    {
        if (run == Guid.Empty || workspace == Guid.Empty) throw new ArgumentException("A run and a workspace are needed.");
        using var db = database.Open(writable: true)!;
        using var tx = db.BeginTransaction(deferred: false);
        WorkspaceDatabase.Prepare(db, tx);
        using var command = db.CreateCommand();
        command.Transaction = tx;
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS agent_run_workspaces (run_id TEXT PRIMARY KEY, workspace_id TEXT NOT NULL) STRICT;
            CREATE TRIGGER IF NOT EXISTS remove_agent_run_workspace AFTER DELETE ON workspace_catalog BEGIN
                DELETE FROM agent_run_workspaces WHERE workspace_id=OLD.workspace_id;
            END;
            """;
        command.ExecuteNonQuery();
        if (TableExists(db, tx, "workspace_project_membership")) PrepareOrigins(db, tx);
        // A correction updates the navigation link without firing the origin trigger a second time.
        command.CommandText = """
            INSERT INTO agent_run_workspaces VALUES ($run,$workspace)
            ON CONFLICT(run_id) DO UPDATE SET workspace_id=excluded.workspace_id;
            """;
        command.Parameters.AddWithValue("$run", run.ToString("D"));
        command.Parameters.AddWithValue("$workspace", workspace.ToString("D"));
        command.ExecuteNonQuery();
        tx.Commit();
    }

    private static void PrepareOrigins(SqliteConnection db, SqliteTransaction tx)
    {
        using var command = db.CreateCommand();
        command.Transaction = tx;
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS agent_run_projects (run_id TEXT PRIMARY KEY, project_id TEXT NOT NULL) STRICT;
            CREATE TRIGGER IF NOT EXISTS record_agent_run_project AFTER INSERT ON agent_run_workspaces BEGIN
                INSERT INTO agent_run_projects
                SELECT NEW.run_id,project_id FROM workspace_project_membership WHERE workspace_id=NEW.workspace_id;
            END;
            CREATE TRIGGER IF NOT EXISTS remove_agent_run_origin AFTER DELETE ON agent_run_workspaces BEGIN
                DELETE FROM agent_run_projects WHERE run_id=OLD.run_id;
            END;
            CREATE TRIGGER IF NOT EXISTS remove_agent_project_origins AFTER DELETE ON workspace_projects BEGIN
                DELETE FROM agent_run_projects WHERE project_id=OLD.project_id;
            END;
            """;
        command.ExecuteNonQuery();
    }

    /// <summary>Removes the rows of these runs and no others: a row that was written meanwhile stays.</summary>
    public void Remove(IReadOnlySet<Guid> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        // Nothing to clean up leaves the database untouched.
        if (!Load().Keys.Any(runs.Contains)) return;
        using var db = database.Open(writable: true)!;
        using var tx = db.BeginTransaction(deferred: false);
        WorkspaceDatabase.Prepare(db, tx);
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

    private static bool TableExists(SqliteConnection db, SqliteTransaction tx, string name)
    {
        using var command = db.CreateCommand();
        command.Transaction = tx;
        command.CommandText = "SELECT 1 FROM sqlite_schema WHERE type='table' AND name=$name";
        command.Parameters.AddWithValue("$name", name);
        return command.ExecuteScalar() is not null;
    }

    private static Dictionary<Guid, Guid> Read(SqliteConnection db, SqliteTransaction tx, bool projects = false)
    {
        var rows = new Dictionary<Guid, Guid>();
        if (!TableExists(db, tx, projects ? "agent_run_projects" : "agent_run_workspaces")) return rows;
        using var command = db.CreateCommand();
        command.Transaction = tx;
        command.CommandText = projects
            ? "SELECT run_id,project_id FROM agent_run_projects JOIN workspace_projects USING(project_id)"
            : "SELECT run_id,workspace_id FROM agent_run_workspaces";
        using var reader = command.ExecuteReader();
        while (reader.Read())
            if (Guid.TryParse(reader.GetString(0), out var run) && run != Guid.Empty &&
                Guid.TryParse(reader.GetString(1), out var owner) && owner != Guid.Empty)
                rows[run] = owner;
        return rows;
    }
}
