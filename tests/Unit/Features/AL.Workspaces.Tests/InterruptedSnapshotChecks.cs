using AL.Workspaces;
using Microsoft.Data.Sqlite;
using static SnapshotFixture;

internal static class InterruptedSnapshotChecks
{
    internal static void Run(SnapshotFixture fixture)
    {
        var folder = TestFolder.Create("al-snapshot-rotation-");
        var path = Path.Combine(folder.FullName, "snapshots.db");
        var prior = fixture.Snapshot with
        {
            Info = fixture.Snapshot.Info with { Kind = WorkspaceSnapshotKind.Automatic, Name = null }
        };
        var changed = fixture.Tab with { ActivePaneId = fixture.First.Id, Root = fixture.Branch with { FirstPercent = 65 } };
        var next = new WorkspaceSnapshot(
            prior.Info with { Id = Guid.NewGuid(), CreatedUtc = prior.Info.CreatedUtc.AddSeconds(1) },
            [fixture.Window with { Tabs = [changed] }]);
        var writer = new WorkspaceSnapshotStore(path);
        writer.SaveAutomatic(prior, keep: 1);

        // FAIL leaves both writes in the open transaction. The store must roll back the insert and the deletion.
        Execute(path, """
            CREATE TRIGGER interrupt_rotation AFTER DELETE ON workspace_snapshots
            WHEN EXISTS (SELECT 1 FROM workspace_snapshots
                         WHERE workspace_id = OLD.workspace_id AND created_utc_ticks > OLD.created_utc_ticks)
            BEGIN
                SELECT RAISE(FAIL, 'interrupted snapshot rotation');
            END;
            """);
        try
        {
            writer.SaveAutomatic(next, keep: 1);
            throw new InvalidOperationException("The test did not interrupt the rotation.");
        }
        catch (SqliteException failure) when (failure.Message.Contains("interrupted snapshot rotation", StringComparison.Ordinal))
        {
            RequireOnly(path, prior);
        }

        Execute(path, "DROP TRIGGER interrupt_rotation;");
        writer.SaveAutomatic(next, keep: 1);
        RequireOnly(path, next);
        folder.Remove();
        Console.WriteLine("PASS interrupted retention preserves the split and active pane, then the next save replaces both");
    }

    private static void RequireOnly(string path, WorkspaceSnapshot expected)
    {
        var reopened = new WorkspaceSnapshotStore(path);
        var id = expected.Info.WorkspaceId;
        var latest = reopened.Latest(id);
        var window = expected.Windows.Single();
        Check(reopened.List(id).SequenceEqual([expected.Info]) && latest?.Info == expected.Info &&
            latest.Windows is [var saved] && saved.Id == window.Id && saved.ActiveTabId == window.ActiveTabId &&
            saved.Tabs.SequenceEqual(window.Tabs), "expected the complete layout at the last committed save");
    }

    private static void Execute(string path, string sql)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
