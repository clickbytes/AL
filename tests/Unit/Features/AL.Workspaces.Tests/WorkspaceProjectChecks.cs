using AL.Workspaces;
using Microsoft.Data.Sqlite;

internal static class WorkspaceProjectChecks
{
    internal static void Run()
    {
        var folder = Directory.CreateTempSubdirectory("al-projects-");
        try
        {
            var path = Path.Combine(folder.FullName, "projects.db");
            var first = Guid.NewGuid();
            var second = Guid.NewGuid();
            var budgets = new WorkspaceBudgetStore(path);
            budgets.Save(first, WorkspaceBudget.Empty with { Project = "AL", SessionCpu = 500 }, "Release");
            budgets.Save(second, WorkspaceBudget.Empty with { Project = "al" }, "Development");
            var store = new WorkspaceProjectStore(path);
            var original = store.Load();
            var id = original.Projects.Single().Id;
            Check(original.Membership[first] == id && original.Membership[second] == id, "legacy membership");
            store.Rename(id, "AL Product");
            store.SetDefaultCpu(id, 1200);
            store.Assign(second, null);
            var reloaded = new WorkspaceProjectStore(path).Load();
            Check(reloaded.Projects.Single() == new WorkspaceProject(id, "AL Product", 1200), "project identity and policy");
            Check(reloaded.Membership[first] == id && !reloaded.Membership.ContainsKey(second), "unassigned does not reimport");
            try
            {
                store.Create("al product");
                throw new InvalidOperationException("Duplicate project was accepted.");
            }
            catch (SqliteException error) when (error.SqliteErrorCode == 19) { }
            store.Delete(id);
            var final = store.Load();
            Check(final.Projects.Count == 0 && final.Membership.Count == 0 &&
                  new WorkspaceCatalogStore(path).List().Count == 2 && budgets.Load()[first].SessionCpu == 500,
                "project deletion preserves sessions and budgets");
            var key = new WorkspaceSessionLink(Guid.NewGuid(), Guid.NewGuid());
            using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                db.Open();
                using var legacy = db.CreateCommand();
                legacy.CommandText = $"""
                    DROP TABLE workspace_terminal_budgets;
                    CREATE TABLE workspace_terminal_budgets (
                      workspace_id TEXT NOT NULL, owner_generation TEXT NOT NULL, terminal_id TEXT NOT NULL,
                      cpu INTEGER NOT NULL CHECK(cpu BETWEEN 1 AND 500),
                      PRIMARY KEY(workspace_id,owner_generation,terminal_id)
                    ) STRICT;
                    INSERT INTO workspace_terminal_budgets VALUES ('{first:D}','{key.OwnerGeneration:D}','{key.SessionId:D}',200);
                    """;
                legacy.ExecuteNonQuery();
            }
            budgets.Save(second, WorkspaceBudget.Empty with { Terminals = new Dictionary<WorkspaceSessionLink, int> { [key] = 1500 } });
            var migratedBudgets = budgets.Load();
            Check(migratedBudgets[first].Terminals[key] == 200 && migratedBudgets[second].Terminals[key] == 1500,
                "legacy terminal CPU rows survive widening");
            folder.Delete(recursive: true);
            Console.WriteLine("PASS project migration, stable identity, policy, membership and deletion");
        }
        catch
        {
            Console.Error.WriteLine($"Project test fixtures retained at {folder.FullName}");
            throw;
        }
    }

    private static void Check(bool success, string scenario)
    {
        if (!success) throw new InvalidOperationException($"Project catalog failed: {scenario}.");
    }
}
