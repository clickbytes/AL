using AL.Workspaces;
using Microsoft.Data.Sqlite;
using static SnapshotFixture;

internal static class BudgetStoreChecks
{
    internal static void Run(SnapshotFixture fixture)
    {
        var owner = fixture.Owner;
        var session = fixture.Session;
        var tab = fixture.Tab;
        var directory = TestFolder.Create("al-workspaces-test-");
        var budgets = new WorkspaceBudgetStore(Path.Combine(directory.FullName, "budgets.db"));
        Check(budgets.Load().Count == 0, "missing budget store");
        var budgetLink = new WorkspaceSessionLink(owner, session);
        budgets.Save(owner, new(" Project ", 880, new Dictionary<Guid, int> { [tab.Id] = 123 })
            { Terminals = new Dictionary<WorkspaceSessionLink, int> { [budgetLink] = 75 } });
        budgets.Save(session, WorkspaceBudget.Empty);
        var budgetPath = Path.Combine(directory.FullName, "budgets.db");
        using (var stored = new SqliteConnection($"Data Source={budgetPath};Pooling=False"))
        {
            stored.Open();
            using var scopes = stored.CreateCommand();
            scopes.CommandText = "SELECT scope FROM workspace_budgets WHERE scope <> ''";
            using var rows = scopes.ExecuteReader();
            Check(rows.Read() && Guid.Parse(rows.GetString(0)) == tab.Id && !rows.Read(), "budget rows use only screen GUID scopes");
        }
        var saved = budgets.Load();
        Check(saved.Count == 2 && saved[owner].Project == "Project" && saved[owner].SessionCpu == 880 &&
            saved[owner].Terminals[budgetLink] == 75 && saved[owner].Screens[tab.Id] == 123 && saved[session].SessionCpu is null, "budget isolation");
        Reject<ArgumentException>(() => budgets.Save(owner, saved[owner] with { SessionCpu = 10001 }), "invalid cap");
        Check(budgets.Load()[owner].SessionCpu == 880, "rejected update preserves policy");
        budgets.Save(owner, WorkspaceBudget.Empty);
        Check(budgets.Load()[owner] is { Screens.Count: 0, Terminals.Count: 0 }, "cleared budget");

        budgets.Save(owner, saved[owner]);
        var budgetCatalog = new WorkspaceCatalogStore(budgetPath);
        Check(budgetCatalog.DeleteSavedSession(budgetCatalog.Find(owner)!) && !budgets.Load().ContainsKey(owner),
            "deleting a saved workspace removes both group and terminal policy rows");
        directory.Remove();
    }
}
