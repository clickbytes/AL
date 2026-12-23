using AL.Workspaces;
using Microsoft.Data.Sqlite;

internal static class AgentHistoryStorageChecks
{
    internal static void Run()
    {
        var folder = Directory.CreateTempSubdirectory("al-run-tables-");
        try
        {
            var path = Path.Combine(folder.FullName, "workspaces.db");
            var folders = new WorkspaceProjectFolderStore(path);
            var runs = new AgentRunWorkspaceStore(path);
            Check(folders.Load().Count == 0 && runs.Load().Count == 0 && !File.Exists(path), "reading creates no database");
            folders.Save(Guid.NewGuid(), null);
            runs.Remove(new HashSet<Guid> { Guid.NewGuid() });
            Check(!File.Exists(path), "clearing nothing creates no database");

            var projects = new WorkspaceProjectStore(path);
            var catalog = new WorkspaceCatalogStore(path);
            var first = projects.Create("First");
            var second = projects.Create("Second");
            var version = Scalar(path, "PRAGMA user_version");
            var projectSchema = Schema(path);
            folders.Save(first.Id, [1, 2]);
            folders.Save(first.Id, [3, 4]);
            folders.Save(second.Id, [5]);
            Check(folders.Load()[first.Id].SequenceEqual(new byte[] { 3, 4 }) && folders.Load().Count == 2, "one folder per project");
            Reject<InvalidOperationException>(() => folders.Save(Guid.NewGuid(), [1]), "a folder needs its project");
            Reject<ArgumentException>(() => folders.Save(first.Id, new byte[32769]), "an oversized payload is refused");
            folders.Save(second.Id, null);
            Check(folders.Load().Keys.SequenceEqual([first.Id]), "a cleared folder is gone");

            var kept = catalog.Create("Kept");
            var removed = catalog.Create("Removed");
            var run = Guid.NewGuid();
            var other = Guid.NewGuid();
            var gone = Guid.NewGuid();
            // A new window has no catalog entry yet.
            var unsaved = Guid.NewGuid();
            runs.Assign(run, removed.WorkspaceId);
            runs.Assign(run, kept.WorkspaceId);
            runs.Assign(other, removed.WorkspaceId);
            runs.Assign(gone, unsaved);
            Check(runs.Load()[run] == kept.WorkspaceId && runs.Load()[gone] == unsaved, "one workspace per run");
            Check(Scalar(path, "PRAGMA user_version") == version && Schema(path) == projectSchema,
                "the existing tables and the schema version are unchanged");

            // The statements an older build runs work with the triggers in place.
            projects.Assign(kept.WorkspaceId, first.Id);
            projects.Delete(first.Id);
            Check(folders.Load().Count == 0 && projects.Load().Membership.Count == 0, "a deleted project takes its folder");
            Check(catalog.DeleteSavedSession(removed) && !runs.Load().ContainsKey(other) && runs.Load().ContainsKey(run),
                "a deleted session takes its runs");
            runs.Remove(new HashSet<Guid> { Guid.NewGuid() });
            Check(runs.Load().Count == 2, "an unknown run changes nothing");
            // A run that starts while the others are cleaned up keeps its row.
            var started = Guid.NewGuid();
            runs.Assign(started, kept.WorkspaceId);
            runs.Remove(new HashSet<Guid> { gone });
            Check(runs.Load().Keys.Order().SequenceEqual(new[] { run, started }.Order()),
                "only the named rows are removed");
            folder.Delete(recursive: true);
            Console.WriteLine("PASS project folders and run sessions in their own tables, removed with their owners");
        }
        catch
        {
            Console.Error.WriteLine($"Run table fixtures retained at {folder.FullName}");
            throw;
        }
    }

    private static string Schema(string path) => (string)Query(path,
        "SELECT group_concat(sql,';') FROM sqlite_schema WHERE name IN ('workspace_projects','workspace_project_membership','workspace_catalog')")!;

    private static long Scalar(string path, string sql) => (long)Query(path, sql)!;

    private static object? Query(string path, string sql)
    {
        using var db = new SqliteConnection($"Data Source={path};Pooling=False");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private static void Reject<T>(Action action, string scenario) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        Check(false, scenario);
    }

    private static void Check(bool success, string scenario)
    {
        if (!success) throw new InvalidOperationException($"Run tables failed: {scenario}.");
    }
}
