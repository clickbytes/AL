using AL.Workspaces;
using Microsoft.Data.Sqlite;

internal static class BudgetTransactionChecks
{
    internal static void Run()
    {
        var directory = Directory.CreateTempSubdirectory("al-budget-transaction-");
        try { Verify(Path.Combine(directory.FullName, "budgets.db")); }
        catch
        {
            Console.Error.WriteLine($"Retained failed budget transaction fixture at {directory.FullName}");
            throw;
        }
        directory.Delete(recursive: true);
        Console.WriteLine("PASS SQLite budget replacement rollback and successful retry after late terminal-row failure");
    }

    private static void Verify(string path)
    {
        var workspace = Guid.NewGuid();
        var oldScreen = Guid.NewGuid();
        var newScreen = Guid.NewGuid();
        var oldTerminal = new WorkspaceSessionLink(Guid.NewGuid(), Guid.NewGuid());
        var newTerminal = new WorkspaceSessionLink(Guid.NewGuid(), Guid.NewGuid());
        var prior = new WorkspaceBudget("Prior", 700, new Dictionary<Guid, int> { [oldScreen] = 300 })
            { Terminals = new Dictionary<WorkspaceSessionLink, int> { [oldTerminal] = 240 } };
        var next = new WorkspaceBudget("Next", 500, new Dictionary<Guid, int> { [newScreen] = 125 })
            { Terminals = new Dictionary<WorkspaceSessionLink, int> { [newTerminal] = 80 } };
        var store = new WorkspaceBudgetStore(path);
        store.Save(workspace, prior);
        using var sql = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        sql.Open();
        using var command = sql.CreateCommand();
        command.CommandText = """
            CREATE TRIGGER reject_terminal_budget BEFORE INSERT ON workspace_terminal_budgets
            WHEN EXISTS (SELECT 1 FROM workspace_budgets WHERE workspace_id=NEW.workspace_id AND project='Next')
            BEGIN SELECT RAISE(ABORT, 'rejected terminal row after group replacement'); END;
            """;
        command.ExecuteNonQuery();
        try
        {
            store.Save(workspace, next);
            throw new InvalidOperationException("The terminal-row failure was not observed.");
        }
        catch (SqliteException error) when (error.SqliteExtendedErrorCode == 1811 &&
            error.Message.Contains("rejected terminal row after group replacement", StringComparison.Ordinal)) { }

        Check(prior);
        command.CommandText = "DROP TRIGGER reject_terminal_budget";
        command.ExecuteNonQuery();
        store.Save(workspace, next);
        Check(next);

        void Check(WorkspaceBudget expected)
        {
            var actual = new WorkspaceBudgetStore(path).Load()[workspace];
            if (actual.Project != expected.Project || actual.SessionCpu != expected.SessionCpu ||
                !actual.Screens.Single().Equals(expected.Screens.Single()) || !actual.Terminals.Single().Equals(expected.Terminals.Single()))
                throw new InvalidOperationException($"Incomplete budget after reopening. Expected {expected.Project}.");
        }
    }
}
