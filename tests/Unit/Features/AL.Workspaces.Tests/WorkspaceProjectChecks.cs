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
            budgets.Save(first, WorkspaceBudget.Empty with { SessionCpu = 500 }, "Release");
            budgets.Save(second, WorkspaceBudget.Empty, "Development");
            var store = new WorkspaceProjectStore(path);
            var id = store.Create("AL").Id;
            store.Assign(first, id);
            store.Assign(second, id);
            var original = store.Load();
            Check(original.Membership[first] == id && original.Membership[second] == id, "membership");
            store.Rename(id, "AL Product");
            store.SetDefaultCpu(id, 1200);
            store.Assign(second, null);
            var reloaded = new WorkspaceProjectStore(path).Load();
            Check(reloaded.Projects.Single() == new WorkspaceProject(id, "AL Product", 1200), "project identity and policy");
            Check(reloaded.Membership[first] == id && !reloaded.Membership.ContainsKey(second), "unassigned stays unassigned");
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
            folder.Delete(recursive: true);
            Console.WriteLine("PASS project identity, policy, membership and deletion");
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
