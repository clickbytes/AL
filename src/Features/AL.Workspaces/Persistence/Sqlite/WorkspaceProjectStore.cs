using Microsoft.Data.Sqlite;

namespace AL.Workspaces;

public sealed record WorkspaceProject(Guid Id, string Name, int? DefaultCpuBasisPoints);
public sealed record WorkspaceProjectCatalog(IReadOnlyList<WorkspaceProject> Projects,
    IReadOnlyDictionary<Guid, Guid> Membership);

public sealed class WorkspaceProjectStore(string path)
{
    private readonly WorkspaceDatabase database = new(path);

    public WorkspaceProjectCatalog Load()
    {
        using (var db = database.Open(writable: false))
        {
            if (db is null) return new([], new Dictionary<Guid, Guid>());
            using var tx = db.BeginTransaction(deferred: true);
            WorkspaceDatabase.RequireSupportedVersion(WorkspaceDatabase.ReadVersion(db, tx));
            if (TableExists(db, tx, "workspace_projects")) return Read(db, tx);
            if (!TableExists(db, tx, "workspace_budgets")) return new([], new Dictionary<Guid, Guid>());
        }
        return Execute(Read);
    }

    private static WorkspaceProjectCatalog Read(SqliteConnection db, SqliteTransaction tx)
    {
        using var projects = Command(db, tx, "SELECT project_id,name,cpu FROM workspace_projects ORDER BY name COLLATE NOCASE");
        using var reader = projects.ExecuteReader();
        var rows = new List<WorkspaceProject>();
        while (reader.Read())
            rows.Add(new(Guid.Parse(reader.GetString(0)), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetInt32(2)));
        reader.Close();

        using var memberships = Command(db, tx, "SELECT workspace_id,project_id FROM workspace_project_membership");
        using var membershipReader = memberships.ExecuteReader();
        var membership = new Dictionary<Guid, Guid>();
        while (membershipReader.Read())
            membership.Add(Guid.Parse(membershipReader.GetString(0)), Guid.Parse(membershipReader.GetString(1)));
        return new WorkspaceProjectCatalog(rows, membership);
    }

    public WorkspaceProject Create(string name) => Execute((db, tx) =>
    {
        var project = new WorkspaceProject(Guid.NewGuid(), NormalizeName(name), null);
        Change(db, tx, "INSERT INTO workspace_projects VALUES ($p,$n,NULL)", ("$p", project.Id), ("$n", project.Name));
        return project;
    });

    public void Rename(Guid project, string name) => Execute((db, tx) =>
        Change(db, tx, "UPDATE workspace_projects SET name=$n WHERE project_id=$p",
            ("$p", project), ("$n", NormalizeName(name))));

    public void SetDefaultCpu(Guid project, int? basisPoints)
    {
        if (basisPoints is < 1 or > 10000) throw new ArgumentOutOfRangeException(nameof(basisPoints));
        Execute((db, tx) => Change(db, tx, "UPDATE workspace_projects SET cpu=$c WHERE project_id=$p",
            ("$p", project), ("$c", basisPoints)));
    }

    public void Assign(Guid workspace, Guid? project, string? initialName = null)
    {
        if (workspace == Guid.Empty) throw new ArgumentException("Workspace ID is empty.", nameof(workspace));
        Execute((db, tx) =>
        {
            if (project is null)
                return Change(db, tx, "DELETE FROM workspace_project_membership WHERE workspace_id=$w", ("$w", workspace));
            WorkspaceCatalogStore.EnsureEntry(db, tx, workspace, initialName);
            return Change(db, tx, """
                INSERT INTO workspace_project_membership
                SELECT $w, project_id FROM workspace_projects WHERE project_id=$p
                ON CONFLICT(workspace_id) DO UPDATE SET project_id=excluded.project_id
                """, ("$w", workspace), ("$p", project)) == 1
                ? 1 : throw new InvalidOperationException("The selected project no longer exists.");
        });
    }

    public void Delete(Guid project) => Execute((db, tx) =>
        Change(db, tx, "DELETE FROM workspace_projects WHERE project_id=$p", ("$p", project)));

    private T Execute<T>(Func<SqliteConnection, SqliteTransaction, T> operation)
    {
        using var db = database.Open(writable: true)!;
        using var tx = db.BeginTransaction(deferred: false);
        WorkspaceDatabase.Migrate(db, tx);
        EnsureSchema(db, tx);
        var result = operation(db, tx);
        tx.Commit();
        return result;
    }

    private static void EnsureSchema(SqliteConnection db, SqliteTransaction tx)
    {
        if (TableExists(db, tx, "workspace_projects")) return;
        Change(db, tx, """
            CREATE TABLE workspace_projects (
                project_id TEXT PRIMARY KEY, name TEXT NOT NULL COLLATE NOCASE UNIQUE,
                cpu INTEGER CHECK(cpu BETWEEN 1 AND 10000)
            ) STRICT;
            CREATE TABLE workspace_project_membership (
                workspace_id TEXT PRIMARY KEY, project_id TEXT NOT NULL
            ) STRICT;
            CREATE TRIGGER remove_project_membership AFTER DELETE ON workspace_projects BEGIN
                DELETE FROM workspace_project_membership WHERE project_id=OLD.project_id;
            END;
            CREATE TRIGGER remove_workspace_project_membership AFTER DELETE ON workspace_catalog BEGIN
                DELETE FROM workspace_project_membership WHERE workspace_id=OLD.workspace_id;
            END;
            """);
        if (!TableExists(db, tx, "workspace_budgets")) return;

        using var legacy = Command(db, tx, """
            SELECT w.workspace_id,trim(b.project) FROM workspace_budgets b
            JOIN workspace_catalog w ON w.workspace_id=b.workspace_id
            WHERE b.scope='' AND trim(b.project)<>'' ORDER BY w.workspace_id
            """);
        using var reader = legacy.ExecuteReader();
        var assignments = new List<(string Workspace, string Name)>();
        while (reader.Read()) assignments.Add((reader.GetString(0), reader.GetString(1)));
        reader.Close();

        foreach (var (workspace, name) in assignments)
        {
            Change(db, tx, "INSERT OR IGNORE INTO workspace_projects VALUES ($p,$n,NULL)", ("$p", Guid.NewGuid()), ("$n", name));
            Change(db, tx, """
                INSERT INTO workspace_project_membership SELECT $w,project_id FROM workspace_projects WHERE name=$n
                """, ("$w", workspace), ("$n", name));
        }
    }

    private static bool TableExists(SqliteConnection db, SqliteTransaction tx, string name)
    {
        using var command = Command(db, tx, "SELECT 1 FROM sqlite_schema WHERE type='table' AND name=$n", ("$n", name));
        return command.ExecuteScalar() is not null;
    }

    private static string NormalizeName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        name = name.Trim();
        if (name.Length > 80 || name.Any(char.IsControl)) throw new ArgumentException("Invalid project name.", nameof(name));
        return name;
    }

    private static int Change(SqliteConnection db, SqliteTransaction tx, string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = Command(db, tx, sql, parameters);
        return command.ExecuteNonQuery();
    }

    private static SqliteCommand Command(SqliteConnection db, SqliteTransaction tx, string sql, params (string Name, object? Value)[] parameters)
    {
        var command = db.CreateCommand();
        command.Transaction = tx;
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value is Guid id ? id.ToString("D") : value ?? DBNull.Value);
        return command;
    }
}
