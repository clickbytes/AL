using AL.Workspaces;
using Microsoft.Data.Sqlite;

internal static class WorkspaceCatalogChecks
{
    internal static void Run()
    {
        var directory = TestFolder.Create("al-workspace-catalog-");
        {
            Check(Path.Combine(directory.FullName, "history.db"));
            CheckDeletion(Path.Combine(directory.FullName, "deletion.db"));
            CheckConcurrentFirstWrites(Path.Combine(directory.FullName, "concurrent.db")).GetAwaiter().GetResult();
        }
        directory.Remove();
    }

    private static void Check(string path)
    {
        var catalog = new WorkspaceCatalogStore(path);
        var reopened = new WorkspaceCatalogStore(path);
        var snapshots = new WorkspaceSnapshotStore(path);
        Require(catalog.List().Count == 0 && !File.Exists(path), "catalog read does not create database");
        var original = SeedOriginal(path);
        var originalInfo = original.Info;
        Guid a = originalInfo.WorkspaceId;
        Require(catalog.List().Single().WorkspaceId == a, "a saved layout adds its workspace to the catalog");

        var collision = OriginalWrite(original, Id(8), originalInfo.Id);
        Throws<SqliteException>(() => snapshots.Save(collision));
        Require(catalog.Find(Id(8)) is null, "failed save rolls the catalog insert back");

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
            snapshots.Latest(a)?.Info == writes[^1].Info && snapshots.Latest(b.WorkspaceId)?.Info == savedB.Info,
            "snapshot reads are scoped");
        Require(snapshots.Delete(savedB.Info.Id) && reopened.Find(b.WorkspaceId) == b, "deleting history preserves catalog entry");

        Execute(path, "PRAGMA user_version=99");
        var before = File.ReadAllBytes(path);
        Throws<InvalidDataException>(() => snapshots.Save(OriginalWrite(original, a, Guid.NewGuid())));
        Throws<InvalidDataException>(() => catalog.Create("Future"));
        Throws<InvalidDataException>(() => catalog.Rename(a, "Future"));
        Throws<InvalidDataException>(() => catalog.List());
        Throws<InvalidDataException>(() => catalog.Find(a));
        Throws<InvalidDataException>(() => snapshots.Load(a, originalInfo.Id));
        Require(File.ReadAllBytes(path).SequenceEqual(before), "another format refuses access and preserves data");
        Console.WriteLine("PASS workspace catalog rollback, A/B isolation, retention and another database format");
    }

    private static void CheckDeletion(string path)
    {
        var catalog = new WorkspaceCatalogStore(path);
        var snapshots = new WorkspaceSnapshotStore(path);
        var original = SeedOriginal(path);
        var first = original.Info;
        var other = catalog.Create("Other session");
        var savedOther = OriginalWrite(original, other.WorkspaceId, Guid.NewGuid());
        snapshots.Save(savedOther);
        Require(!snapshots.Delete(first.Id, other.WorkspaceId) &&
            snapshots.Load(first.WorkspaceId, first.Id) is not null, "layout deletion is workspace scoped");
        var expected = catalog.Find(first.WorkspaceId)!;
        Require(catalog.Rename(first.WorkspaceId, "Renamed during confirmation") &&
            !catalog.DeleteSavedSession(expected) &&
            snapshots.Load(first.WorkspaceId, first.Id) is not null, "stale session deletion leaves snapshots intact");
        Require(catalog.DeleteSavedSession(catalog.Find(first.WorkspaceId)!) &&
            catalog.Find(first.WorkspaceId) is null && snapshots.List(first.WorkspaceId).Count == 0 &&
            catalog.Find(other.WorkspaceId) == other && snapshots.Load(other.WorkspaceId, savedOther.Info.Id) is not null,
            "deletion removes only the selected session and its history");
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
                (snapshots.Latest(write.Id) is not null) == write.HasSnapshot),
            "concurrent first writes retain all catalog entries and snapshots");
        Console.WriteLine("PASS 12 concurrent first writes to a fresh workspace database");
    }

    private static WorkspaceSnapshot SeedOriginal(string path)
    {
        var pane = new WorkspacePaneSnapshot(Id(1), "cmd", "workspace-root", 15, new(Id(2), Id(3)));
        var tab = new WorkspaceTabSnapshot(Id(4), pane.Id, pane);
        var snapshot = new WorkspaceSnapshot(
            new(Id(6), Id(7), new(2026, 12, 19, 0, 0, 0, TimeSpan.Zero), "Original", WorkspaceSnapshotKind.Named,
                WorkspaceSnapshot.CurrentSchemaVersion),
            [new(Id(5), WorkspaceWindowMode.Normal, "Carbon", tab.Id, [tab])]);
        new WorkspaceSnapshotStore(path).Save(snapshot);
        return snapshot;
    }

    private static object? Execute(string path, string sql)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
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
