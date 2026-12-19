using System.Runtime.InteropServices;
using System.Text.Json;
using AL.Workspaces;
using Microsoft.Data.Sqlite;

internal static class SqliteFailureChecks
{
    private const int SqliteFull = 13;

    internal static void Run()
    {
        var directory = Directory.CreateTempSubdirectory("al-workspace-full-");
        try { CheckDatabase(Path.Combine(directory.FullName, "full.db")); }
        finally { directory.Delete(recursive: true); }
    }

    private static void CheckDatabase(string path)
    {
        var generation = Guid.NewGuid();
        var session = Guid.NewGuid();
        var pane = new WorkspacePaneSnapshot(Guid.NewGuid(), "cmd", "workspace-root", 15, new(generation, session));
        var tab = new WorkspaceTabSnapshot(Guid.NewGuid(), pane.Id, pane);
        var window = new WorkspaceWindowSnapshot(Guid.NewGuid(), WorkspaceWindowMode.Normal, "Carbon", tab.Id, [tab]);
        var snapshot = new WorkspaceSnapshot(
            new(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, "Prior layout", WorkspaceSnapshotKind.Named,
                WorkspaceSnapshot.CurrentSchemaVersion),
            [window]);
        var large = snapshot with
        {
            Info = snapshot.Info with
            {
                Id = Guid.NewGuid(),
                CreatedUtc = snapshot.Info.CreatedUtc.AddSeconds(1),
                Kind = WorkspaceSnapshotKind.Automatic,
                Name = null,
            },
            Windows = Enumerable.Range(0, 3).Select(_ => LargeWindow()).ToArray(),
        };
        var store = new WorkspaceSnapshotStore(path);
        store.Save(snapshot);
        var oldAutomatic = Enumerable.Range(1, 3).Select(age => snapshot with
        {
            Info = large.Info with { Id = Guid.NewGuid(), CreatedUtc = snapshot.Info.CreatedUtc.AddSeconds(-age) },
        }).ToArray();
        foreach (var old in oldAutomatic) store.Save(old);
        var another = oldAutomatic[0] with { Info = oldAutomatic[0].Info with
            { Id = Guid.NewGuid(), WorkspaceId = Guid.NewGuid() } };
        store.Save(another);
        long pages;
        using (var raw = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()))
        {
            raw.Open();
            pages = (long)Scalar(raw, "PRAGMA page_count");
            CheckPrivateFields((byte[])Scalar(raw, "SELECT payload FROM workspace_snapshots WHERE kind=1"));
        }

        using (var limit = new PageLimit(path, pages))
        {
            try
            {
                store.SaveAutomatic(large, keep: 2);
                throw new InvalidOperationException("Expected SQLITE_FULL from WorkspaceSnapshotStore.SaveAutomatic.");
            }
            catch (SqliteException failure) when (failure.SqliteErrorCode == SqliteFull &&
                failure.SqliteExtendedErrorCode == SqliteFull)
            {
                Require(limit.Applied == 1, "one writer received the isolated page limit");
            }
        }

        var recovered = store.LatestCompatible(snapshot.Info.WorkspaceId);
        Require(recovered?.Info == snapshot.Info && store.Load(large.Info.Id) is null &&
            store.List(snapshot.Info.WorkspaceId).SequenceEqual([snapshot.Info, .. oldAutomatic.Select(old => old.Info)]) &&
            store.LatestCompatible(another.Info.WorkspaceId)?.Info == another.Info,
            "SQLITE_FULL preserves prior snapshots without pruning");
        var profiles = new HashSet<string> { "cmd" };
        var themes = new HashSet<string> { "Carbon" };
        WorkspacePaneRestore Plan(WorkspaceOwnerInventory? owner) =>
            WorkspaceRestorePlanner.Plan(recovered!, profiles, themes, owner, pane.Id).Single();

        Require(Plan(null) is { Status: WorkspaceRestoreStatus.Unknown, LiveAttachment: null } &&
            Plan(new(Guid.Empty, new HashSet<Guid> { session }, new HashSet<Guid>())) is
                { Status: WorkspaceRestoreStatus.Unknown, LiveAttachment: null }, "unavailable owner stays unknown");
        Require(Plan(new(Guid.NewGuid(), new HashSet<Guid> { session }, new HashSet<Guid>())) is
            { Status: WorkspaceRestoreStatus.OwnerChanged, LiveAttachment: null }, "new owner rejects persisted attachment");
        Require(Plan(new(generation, new HashSet<Guid>(), new HashSet<Guid>())) is
            { Status: WorkspaceRestoreStatus.Interrupted, LiveAttachment: null }, "missing session does not attach");
        Require(Plan(new(generation, new HashSet<Guid> { session }, new HashSet<Guid>())).LiveAttachment == pane.Session,
            "matching live owner can attach prior session");

        store.SaveAutomatic(large, keep: 2);
        using var check = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        check.Open();
        Require((long)Scalar(check, "PRAGMA page_count") > pages &&
            store.LatestCompatible(snapshot.Info.WorkspaceId)?.Info == large.Info, "bounded snapshot fits after quota removal");
        Require(store.List(snapshot.Info.WorkspaceId).SequenceEqual([large.Info, snapshot.Info, oldAutomatic[0].Info]) &&
            store.List(another.Info.WorkspaceId).SequenceEqual([another.Info]), "retention keeps only two local automatic snapshots");
        Console.WriteLine($"PASS SQLITE_FULL={SqliteFull}, prior snapshot and private fields, owner-state plans, retry; pages {pages}->{Scalar(check, "PRAGMA page_count")}");
    }

    private static WorkspaceWindowSnapshot LargeWindow()
    {
        var tabs = Enumerable.Range(0, 10).Select(_ =>
        {
            var panes = Enumerable.Range(0, 4)
                .Select(_ => new WorkspacePaneSnapshot(Guid.NewGuid(), "cmd", "workspace-root", 18,
                    new(Guid.NewGuid(), Guid.NewGuid()))).ToArray();
            return new WorkspaceTabSnapshot(Guid.NewGuid(), panes[0].Id,
                Split(WorkspaceSplitAxis.Horizontal,
                    Split(WorkspaceSplitAxis.Vertical, panes[0], panes[1]),
                    Split(WorkspaceSplitAxis.Vertical, panes[2], panes[3])));
        }).ToArray();
        return new(Guid.NewGuid(), WorkspaceWindowMode.Maximized, "Carbon", tabs[0].Id, tabs);
    }

    private static WorkspaceSplitSnapshot Split(WorkspaceSplitAxis axis, WorkspaceNodeSnapshot first,
        WorkspaceNodeSnapshot second) => new(Guid.NewGuid(), axis, 50, first, second);

    private static void CheckPrivateFields(byte[] payload)
    {
        using var json = JsonDocument.Parse(payload);
        Keys(json.RootElement, "windows");
        var window = json.RootElement.GetProperty("windows").EnumerateArray().Single();
        var tab = window.GetProperty("tabs").EnumerateArray().Single();
        var pane = tab.GetProperty("root");
        Keys(window, "id", "mode", "themeId", "activeTabId", "tabs", "screenLayout");
        Keys(tab, "id", "activePaneId", "root");
        Keys(pane, "nodeType", "id", "profileId", "workingDirectoryId", "fontSizeDip", "session");
        Keys(pane.GetProperty("session"), "ownerGeneration", "sessionId");
    }

    private static void Keys(JsonElement value, params string[] allowed) =>
        Require(value.EnumerateObject().Select(field => field.Name).Order(StringComparer.Ordinal)
            .SequenceEqual(allowed.Order(StringComparer.Ordinal)), "exact persisted field set");

    private static object Scalar(SqliteConnection db, string sql)
    {
        using var command = db.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar()!;
    }

    private static void Require(bool condition, string check)
    {
        if (!condition) throw new InvalidOperationException(check);
    }

    // max_page_count applies to a handle. The store opens its own handle for Save.
    private sealed class PageLimit : IDisposable
    {
        private readonly Initialize initialize;
        private readonly nint pointer;
        internal int Applied { get; private set; }

        internal PageLimit(string path, long pages)
        {
            initialize = (db, _, _) =>
            {
                var name = Marshal.PtrToStringUTF8(DbFilename(db, "main"));
                if (!string.Equals(path, name, StringComparison.OrdinalIgnoreCase)) return 0;
                var result = Execute(db, $"PRAGMA max_page_count={pages}", 0, 0, 0);
                if (result == 0) Applied++;
                return result;
            };
            pointer = Marshal.GetFunctionPointerForDelegate(initialize);
            Require(AutoExtension(pointer) == 0, "register scoped SQLite page limit");
        }

        public void Dispose()
        {
            Require(CancelAutoExtension(pointer) == 1, "unregister scoped SQLite page limit");
            GC.KeepAlive(initialize);
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Initialize(nint db, nint error, nint api);

        [DllImport("e_sqlite3", EntryPoint = "sqlite3_auto_extension", CallingConvention = CallingConvention.Cdecl)]
        private static extern int AutoExtension(nint entry);

        [DllImport("e_sqlite3", EntryPoint = "sqlite3_cancel_auto_extension", CallingConvention = CallingConvention.Cdecl)]
        private static extern int CancelAutoExtension(nint entry);

        [DllImport("e_sqlite3", EntryPoint = "sqlite3_db_filename", CallingConvention = CallingConvention.Cdecl)]
        private static extern nint DbFilename(nint db, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);

        [DllImport("e_sqlite3", EntryPoint = "sqlite3_exec", CallingConvention = CallingConvention.Cdecl)]
        private static extern int Execute(nint db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql,
            nint callback, nint argument, nint error);
    }
}
