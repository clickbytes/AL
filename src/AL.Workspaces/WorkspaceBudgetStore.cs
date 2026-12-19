using Microsoft.Data.Sqlite;

namespace AL.Workspaces;

public sealed record WorkspaceBudget(string Project, int? SessionCpu, IReadOnlyDictionary<Guid, int> Screens)
{
    public static WorkspaceBudget Empty => new("", null, new Dictionary<Guid, int>());
}

// Limits use basis points of total machine CPU. A missing row means no group limit.
public sealed class WorkspaceBudgetStore(string path)
{
    private readonly WorkspaceDatabase database = new(path);

    public Dictionary<Guid, WorkspaceBudget> Load()
    {
        using var db = database.Open(writable: false);
        if (db is null) return [];
        using var transaction = db.BeginTransaction(deferred: true);
        WorkspaceDatabase.RequireSupportedVersion(WorkspaceDatabase.ReadVersion(db, transaction));
        using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT 1 FROM sqlite_schema WHERE type='table' AND name='workspace_budgets'";
        if (command.ExecuteScalar() is null) return [];
        command.CommandText = "SELECT workspace_id,scope,project,cpu FROM workspace_budgets ORDER BY scope";
        using var reader = command.ExecuteReader();
        var rows = new Dictionary<Guid, WorkspaceBudget>();
        while (reader.Read())
        {
            var id = Guid.Parse(reader.GetString(0));
            var scope = reader.GetString(1);
            var prior = rows.GetValueOrDefault(id) ?? WorkspaceBudget.Empty;
            if (scope == "")
                rows[id] = prior with { Project = reader.GetString(2), SessionCpu = reader.IsDBNull(3) ? null : reader.GetInt32(3) };
            else
                rows[id] = prior with { Screens = new Dictionary<Guid, int>(prior.Screens) { [Guid.Parse(scope)] = reader.GetInt32(3) } };
        }
        return rows;
    }

    public void Save(Guid id, WorkspaceBudget budget, string? initialName = null)
    {
        if (id == Guid.Empty || budget.Project.Length > 80 || budget.Project.Any(char.IsControl) ||
            budget.SessionCpu is < 1 or > 10000 || budget.Screens.Any(p => p.Key == Guid.Empty || p.Value is < 1 or > 10000))
            throw new ArgumentException("Invalid project or CPU budget.");
        using var db = database.Open(writable: true)!;
        using var tx = db.BeginTransaction(deferred: false);
        WorkspaceDatabase.Migrate(db, tx);
        WorkspaceCatalogStore.EnsureEntry(db, tx, id, initialName);
        using var command = db.CreateCommand();
        command.Transaction = tx;
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS workspace_budgets (
              workspace_id TEXT NOT NULL, scope TEXT NOT NULL, project TEXT NOT NULL,
              cpu INTEGER CHECK(cpu BETWEEN 1 AND 10000),
              PRIMARY KEY(workspace_id, scope)
            ) STRICT;
            DELETE FROM workspace_budgets WHERE workspace_id=$id;
            """;
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        command.ExecuteNonQuery();
        command.CommandText = "INSERT INTO workspace_budgets VALUES ($id,$scope,$project,$cpu)";
        var scope = command.Parameters.AddWithValue("$scope", "");
        var project = command.Parameters.AddWithValue("$project", budget.Project.Trim());
        var cpu = command.Parameters.AddWithValue("$cpu", (object?)budget.SessionCpu ?? DBNull.Value);
        command.ExecuteNonQuery();
        foreach (var item in budget.Screens)
        {
            scope.Value = item.Key.ToString("D");
            project.Value = "";
            cpu.Value = item.Value;
            command.ExecuteNonQuery();
        }
        tx.Commit();
    }
}
