using System.Text;
using AL.Workspaces;
using Microsoft.Data.Sqlite;

internal static class WorkspaceCatalogChecks
{
    // Payload emitted by the pre-change AL.Workspaces assembly via WorkspaceSnapshotStore.Save.
    private const string OriginalPayload = """
        [{"id":"00000005-0000-0000-0000-000000000000","mode":0,"themeId":"Carbon","activeTabId":"00000004-0000-0000-0000-000000000000","tabs":[{"id":"00000004-0000-0000-0000-000000000000","activePaneId":"00000001-0000-0000-0000-000000000000","root":{"nodeType":"pane","profileId":"cmd","workingDirectoryId":"workspace-root","fontSizeDip":15,"session":{"ownerGeneration":"00000002-0000-0000-0000-000000000000","sessionId":"00000003-0000-0000-0000-000000000000"},"id":"00000001-0000-0000-0000-000000000000"}}]}]
        """;

    internal static void Run()
    {
        var directory = Directory.CreateTempSubdirectory("al-workspace-catalog-");
        try
        {
            Check(Path.Combine(directory.FullName, "history.db"));
            CheckDeletion(Path.Combine(directory.FullName, "deletion.db"));
            CheckConcurrentFirstWrites(Path.Combine(directory.FullName, "concurrent.db")).GetAwaiter().GetResult();
        }
        finally { directory.Delete(recursive: true); }
    }

    private static void Check(string path)
    {
        var catalog = new WorkspaceCatalogStore(path);
        var reopened = new WorkspaceCatalogStore(path);
        var snapshots = new WorkspaceSnapshotStore(path);
        Require(catalog.List().Count == 0 && !File.Exists(path), "catalog read does not create database");
        var originalInfo = SeedOriginal(path);
        Guid a = originalInfo.WorkspaceId;
        var original = snapshots.Load(a, originalInfo.Id)!;
        Require(original.Info == originalInfo && original.Windows.Single().Tabs.Single().Root is WorkspacePaneSnapshot
            { Id: var pane, Session: { OwnerGeneration: var generation, SessionId: var session } }
            && pane == Id(1) && generation == Id(2) && session == Id(3), "legacy payload preserves identity");
        Require(catalog.List().Single().WorkspaceId == a && (long)Execute(path, "PRAGMA user_version")! == 2,
            "legacy read leaves the database at v2");

        var collision = OriginalWrite(original, Id(8), originalInfo.Id);
        Throws<SqliteException>(() => snapshots.Save(collision));
        Require((long)Execute(path, "PRAGMA user_version")! == 2 &&
            (long)Execute(path, "SELECT count(*) FROM sqlite_schema WHERE name='workspace_catalog'")! == 0,
            "failed save rolls migration and catalog insert back");

        Require(catalog.Rename(a, "Renamed A") && reopened.Find(a)?.Name == "Renamed A", "rename survives another open");
        var b = catalog.Create("Session B");
        Throws<SqliteException>(() => reopened.Create(b.WorkspaceId, "Collision"));
        var savedB = OriginalWrite(original, b.WorkspaceId, Guid.NewGuid());
        snapshots.SaveAutomatic(savedB, keep: 10, initialName: "Stale title");
        Require(reopened.Find(b.WorkspaceId)?.Name == "Session B", "autosave never overwrites a chosen session name");
        var writes = Enumerable.Range(1, 11)
            .Select(sequence => OriginalWrite(original, a, Guid.NewGuid(), sequence)).ToArray();
        foreach (var write in writes.Reverse()) snapshots.SaveAutomatic(write, keep: 10);
        Require(reopened.List().Count == 2 && reopened.Find(b.WorkspaceId) == b &&
            snapshots.List(b.WorkspaceId).SequenceEqual([savedB.Info]) &&
            snapshots.List(a).SequenceEqual([.. writes.Skip(1).Reverse().Select(write => write.Info), originalInfo]),
            "out-of-order A retention leaves B and named history intact");
        Require(snapshots.Load(b.WorkspaceId, writes[^1].Info.Id) is null && snapshots.Load(a, savedB.Info.Id) is null &&
            snapshots.Load(a, writes[^1].Info.Id)?.Info == writes[^1].Info &&
            snapshots.Load(a, originalInfo.Id)?.Info == originalInfo &&
            snapshots.LatestCompatible(a)?.Info == writes[^1].Info && snapshots.LatestCompatible(b.WorkspaceId)?.Info == savedB.Info,
            "snapshot reads are scoped and both payload versions remain readable");
        Require(((byte[])Execute(path, "SELECT payload FROM workspace_snapshots WHERE schema_version=1")!)
            .SequenceEqual(Encoding.UTF8.GetBytes(OriginalPayload)), "migration preserves original bytes");
        Require(snapshots.Delete(savedB.Info.Id) && reopened.Find(b.WorkspaceId) == b, "deleting history preserves catalog entry");

        Execute(path, "PRAGMA user_version=99");
        var before = File.ReadAllBytes(path);
        Throws<InvalidDataException>(() => snapshots.Save(OriginalWrite(original, a, Guid.NewGuid())));
        Throws<InvalidDataException>(() => catalog.Create("Future"));
        Throws<InvalidDataException>(() => catalog.Rename(a, "Future"));
        Throws<InvalidDataException>(() => catalog.List());
        Throws<InvalidDataException>(() => catalog.Find(a));
        Require(File.ReadAllBytes(path).SequenceEqual(before) && snapshots.Load(a, originalInfo.Id)?.Info == originalInfo,
            "future database refuses writes and preserves data");
        Console.WriteLine("PASS workspace catalog v2 migration rollback, legacy bytes, A/B isolation, retention and future database");
    }

    private static void CheckDeletion(string path)
    {
        var catalog = new WorkspaceCatalogStore(path);
        var snapshots = new WorkspaceSnapshotStore(path);
        var legacy = SeedOriginal(path);
        var original = snapshots.Load(legacy.WorkspaceId, legacy.Id)!;
        var other = catalog.Create("Other session");
        var savedOther = OriginalWrite(original, other.WorkspaceId, Guid.NewGuid());
        snapshots.Save(savedOther);
        Require(!snapshots.Delete(legacy.Id, other.WorkspaceId) &&
            snapshots.Load(legacy.WorkspaceId, legacy.Id) is not null, "layout deletion is workspace scoped");
        var expected = catalog.Find(legacy.WorkspaceId)!;
        Require(catalog.Rename(legacy.WorkspaceId, "Renamed during confirmation") &&
            !catalog.DeleteSavedSession(expected) &&
            snapshots.Load(legacy.WorkspaceId, legacy.Id) is not null, "stale session deletion leaves snapshots intact");
        Require(catalog.DeleteSavedSession(catalog.Find(legacy.WorkspaceId)!) &&
            catalog.Find(legacy.WorkspaceId) is null && snapshots.List(legacy.WorkspaceId).Count == 0 &&
            catalog.Find(other.WorkspaceId) == other && snapshots.Load(other.WorkspaceId, savedOther.Info.Id) is not null,
            "deletion removes only the selected legacy session and its history");
        Require(snapshots.Delete(savedOther.Info.Id, other.WorkspaceId) &&
            catalog.Find(other.WorkspaceId) == other, "single layout deletion preserves the session");
    }

    private static WorkspaceSnapshot OriginalWrite(WorkspaceSnapshot original, Guid workspaceId, Guid id, int seconds = 1) =>
        original with { Info = new(id, workspaceId, original.Info.CreatedUtc.AddSeconds(seconds), null,
            WorkspaceSnapshotKind.Automatic, WorkspaceSnapshot.CurrentSchemaVersion) };

    private static async Task CheckConcurrentFirstWrites(string path)
    {
        var pane = new WorkspacePaneSnapshot(Guid.NewGuid(), "cmd");
        var tab = new WorkspaceTabSnapshot(Guid.NewGuid(), pane.Id, pane);
        var window = new WorkspaceWindowSnapshot(Guid.NewGuid(), WorkspaceWindowMode.Normal, "Carbon", tab.Id, [tab]);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var writes = Enumerable.Range(0, 12).Select(async index =>
        {
            Guid id = Guid.NewGuid();
            await start.Task;
            if (index % 2 == 0)
                new WorkspaceCatalogStore(path).Create(id, $"Session {index}");
            else
                new WorkspaceSnapshotStore(path).Save(new(new(Guid.NewGuid(), id, DateTimeOffset.UtcNow, null,
                    WorkspaceSnapshotKind.Automatic, WorkspaceSnapshot.CurrentSchemaVersion), [window]));
            return (Id: id, HasSnapshot: index % 2 != 0);
        }).ToArray();
        start.SetResult();
        var completed = await Task.WhenAll(writes);
        var catalog = new WorkspaceCatalogStore(path);
        var snapshots = new WorkspaceSnapshotStore(path);
        Require(catalog.List().Count == completed.Length &&
            completed.All(write => catalog.Find(write.Id) is not null &&
                (snapshots.LatestCompatible(write.Id) is not null) == write.HasSnapshot),
            "concurrent first writes retain all catalog entries and snapshots");
        Console.WriteLine("PASS 12 concurrent first writes to a fresh workspace database");
    }

    private static WorkspaceSnapshotInfo SeedOriginal(string path)
    {
        using (File.Create(path)) { }
        new WorkspaceSnapshotStore(path).List(Id(7));
        var info = new WorkspaceSnapshotInfo(Id(6), Id(7), new(2026, 12, 19, 0, 0, 0, TimeSpan.Zero),
            "Original v1", WorkspaceSnapshotKind.Named, 1);
        Execute(path, """
            CREATE TABLE workspace_snapshots (
                id TEXT NOT NULL PRIMARY KEY, workspace_id TEXT NOT NULL, created_utc_ticks INTEGER NOT NULL,
                name TEXT, kind INTEGER NOT NULL, schema_version INTEGER NOT NULL, payload BLOB NOT NULL
            ) STRICT;
            CREATE INDEX workspace_snapshots_latest ON workspace_snapshots(workspace_id, created_utc_ticks DESC, id DESC);
            PRAGMA user_version = 2;
            INSERT INTO workspace_snapshots VALUES ($id,$workspace,$ticks,$name,1,1,$payload);
            """, command =>
        {
            command.Parameters.AddWithValue("$id", info.Id.ToString("D"));
            command.Parameters.AddWithValue("$workspace", info.WorkspaceId.ToString("D"));
            command.Parameters.AddWithValue("$ticks", info.CreatedUtc.UtcTicks);
            command.Parameters.AddWithValue("$name", info.Name!);
            command.Parameters.AddWithValue("$payload", Encoding.UTF8.GetBytes(OriginalPayload));
        });
        return info;
    }

    private static object? Execute(string path, string sql, Action<SqliteCommand>? bind = null)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        bind?.Invoke(command);
        return command.ExecuteScalar();
    }

    private static Guid Id(int value) => new(value, 0, 0, new byte[8]);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}
