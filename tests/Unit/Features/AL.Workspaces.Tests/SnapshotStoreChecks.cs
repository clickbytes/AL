using AL.Workspaces;
using Microsoft.Data.Sqlite;
using static SnapshotFixture;

internal static class SnapshotStoreChecks
{
    internal static void Run(SnapshotFixture fixture)
    {
        var session = fixture.Session;
        var first = fixture.First;
        var second = fixture.Second;
        var branch = fixture.Branch;
        var tab = fixture.Tab;
        var dock = fixture.Dock;
        var window = fixture.Window;
        var snapshot = fixture.Snapshot;
        var profiles = fixture.Profiles;
        var themes = fixture.Themes;
        var live = fixture.Live;
        var following = fixture.Following;
        var directory = TestFolder.Create("al-workspaces-test-");
        // The block closes the raw connection before the folder is removed.
        {
            var file = Path.Combine(directory.FullName, "sessions.db");
            var store = new WorkspaceSnapshotStore(file);
            Check(store.List(snapshot.Info.WorkspaceId).Count == 0 && !File.Exists(file), "read does not create database");
            store.Save(snapshot);
            Check(store.LastSavedWorkspace() == snapshot.Info.WorkspaceId, "last saved session identity");
            var loaded = store.Load(snapshot.Info.Id);
            Check(loaded?.Info == snapshot.Info && loaded.Windows.Single().Tabs.Single().Root == branch &&
                loaded.Windows.Single().MarkerId == "package" && loaded.Windows.Single().Tabs.Single().MarkerId == "tests",
                "typed topology, SSH profile metadata and session/screen marker round trip");
            Check(loaded?.Windows.Single().Dock is { Width: 345, Visible: true, Pinned: false, SplitPercent: 62,
                    LowerActive: true, View: "files", Upper.Selected: "assistant", Lower.Selected: "files" } savedDock &&
                savedDock.Upper.Tabs.SequenceEqual(dock.Upper.Tabs) && savedDock.Lower.Tabs.SequenceEqual(dock.Lower!.Tabs),
                "right dock groups, order, active view, pin and split round trip");
            Reject<SqliteException>(() => store.Save(snapshot), "duplicate identifier must not overwrite an existing snapshot");
            var foreignStore = new WorkspaceSnapshotStore(Path.Combine(directory.FullName, "foreign.db"));
            foreignStore.Save(snapshot with { Windows = [window with { Dock = fixture.Foreign }] });
            Check(foreignStore.Load(snapshot.Info.Id)?.Windows.Single().Dock is { View: "git.history", Upper.Tabs.Length: 2 },
                "an unknown dock view is read as it was saved");
            var followingStore = new WorkspaceSnapshotStore(Path.Combine(directory.FullName, "following.db"));
            followingStore.Save(following);
            Check(followingStore.Load(following.Info.Id)?.Windows.Single() is { ThemeId: null, MarkerId: "package" },
                "a window without a theme round-trips");

            var invalidPane = first with { ProfileId = "C:/arbitrary.exe" };
            Reject<InvalidDataException>(() => store.Save(snapshot with
            {
                Windows = [window with { Tabs = [tab with { Root = branch with { First = invalidPane } }] }]
            }), "free-form executable paths are rejected");
            Reject<InvalidDataException>(() => store.Save(snapshot with
            {
                Windows = [window with { Tabs = [tab with { Root = branch with { First = first with { ConnectionProfileId = Guid.Empty } } }] }]
            }), "empty connection profile IDs are rejected");
            Reject<InvalidDataException>(() => store.Save(snapshot with
            {
                Windows = [window with { Tabs = [tab with { Root = branch with { First = second } }] }]
            }), "duplicate persisted nodes are rejected");

            using var raw = new SqliteConnection($"Data Source={file};Pooling=False");
            raw.Open();
            void Sql(string sql)
            {
                using var command = raw.CreateCommand();
                command.CommandText = sql;
                command.ExecuteNonQuery();
            }
            long Scalar(string sql)
            {
                using var command = raw.CreateCommand();
                command.CommandText = sql;
                return (long)command.ExecuteScalar()!;
            }
            Check(Scalar("""
                SELECT count(*) FROM workspace_snapshots
                WHERE json_valid(CAST(payload AS TEXT)) AND json_type(CAST(payload AS TEXT), '$.windows[0].tabs[0].root.first.profileId')='text'
                  AND instr(CAST(payload AS TEXT), 'transcript')=0 AND instr(CAST(payload AS TEXT), 'environment')=0
                  AND instr(CAST(payload AS TEXT), 'commandLine')=0 AND instr(CAST(payload AS TEXT), 'canWrite')=0
                """) == 1, "stored payload contains layout fields and no execution state");
            void AddUnreadable(Guid id, int version, string payloadSql)
            {
                using var command = raw.CreateCommand();
                command.CommandText = $"""
                    INSERT INTO workspace_snapshots
                    SELECT $id,workspace_id,created_utc_ticks+1,NULL,0,$version,{payloadSql}
                    FROM workspace_snapshots WHERE id=$source
                    """;
                command.Parameters.AddWithValue("$id", id.ToString("D"));
                command.Parameters.AddWithValue("$source", snapshot.Info.Id.ToString("D"));
                command.Parameters.AddWithValue("$version", version);
                command.ExecuteNonQuery();
            }
            // A session whose last screen was closed is saved with no screens, and restores with none.
            var emptied = window with { ActiveTabId = Guid.Empty, Tabs = [], ScreenLayout = null };
            var emptiedId = Guid.NewGuid();
            store.Save(snapshot with { Info = snapshot.Info with { Id = emptiedId }, Windows = [emptied] });
            var reread = store.Load(emptiedId) ?? throw new InvalidOperationException("the empty session layout was not read back");
            Check(reread.Windows.Single().Tabs.Length == 0 &&
                WorkspaceRestorePlanner.Plan(reread, profiles, themes, live).Count == 0, "a session without screens round trips");
            Sql($"DELETE FROM workspace_snapshots WHERE id='{emptiedId:D}'");
            Reject<InvalidDataException>(() => store.Save(snapshot with { Windows = [emptied with { ActiveTabId = tab.Id }] }),
                "a window without screens names no active screen");
            var namedId = Guid.NewGuid();
            var namedTab = tab with { DisplayName = "Backend", Root = branch with { First = first with { DisplayName = "Build" } } };
            store.Save(snapshot with { Info = snapshot.Info with { Id = namedId }, Windows = [window with { Tabs = [namedTab] }] });
            Check(store.Load(namedId)?.Windows.Single().Tabs.Single() == namedTab, "screen and pane aliases round trip");
            Sql($"DELETE FROM workspace_snapshots WHERE id='{namedId:D}'");
            Reject<InvalidDataException>(() => store.Save(snapshot with
            {
                Windows = [window with { Tabs = [tab with { DisplayName = "Unsafe\nname" }] }]
            }), "reject multiline screen names");
            Console.WriteLine("PASS screen and pane names, invalid label rejection");
            var future = Guid.NewGuid();
            var corrupt = Guid.NewGuid();
            var oversized = Guid.NewGuid();
            var duplicate = Guid.NewGuid();
            var other = Guid.NewGuid();
            var current = WorkspaceSnapshot.CurrentSchemaVersion;
            AddUnreadable(future, 99, "payload");
            AddUnreadable(other, current - 1, "payload");
            AddUnreadable(corrupt, current, "X'00'");
            AddUnreadable(oversized, current, "zeroblob(262145)");
            AddUnreadable(duplicate, current, """
                CAST(replace(CAST(payload AS TEXT), '"themeId":"Midnight"', '"themeId":"Carbon","themeId":"Midnight"') AS BLOB)
                """);
            Check(store.List(snapshot.Info.WorkspaceId).Count == 6 && store.Load(future) is null && store.Load(other) is null &&
                store.Load(corrupt) is null && store.Load(oversized) is null && store.Load(duplicate) is null &&
                store.Latest(snapshot.Info.WorkspaceId)?.Info.Id == snapshot.Info.Id,
                "records of another format, corrupt and oversized records stay listed and do not replace the last valid snapshot");

            var next = snapshot with { Info = snapshot.Info with { Id = Guid.NewGuid(), CreatedUtc = snapshot.Info.CreatedUtc.AddSeconds(1) } };
            Sql("""
                CREATE TRIGGER reject_snapshot BEFORE INSERT ON workspace_snapshots BEGIN
                    SELECT RAISE(ABORT, 'simulated failed write');
                END;
                """);
            Reject<SqliteException>(() => store.Save(next), "forced write failure");
            Check(store.Latest(snapshot.Info.WorkspaceId)?.Info.Id == snapshot.Info.Id, "failed save retains the prior row");
            Sql("DROP TRIGGER reject_snapshot;");
            store.Save(next);
            Check(store.Latest(snapshot.Info.WorkspaceId)?.Info.Id == next.Info.Id, "save after the failure");

            foreach (var version in new[] { 1, 2, 4, 99 })
            {
                Sql($"PRAGMA user_version={version};");
                var before = Contents(file);
                Reject<InvalidDataException>(() => store.Save(next), "another database format refuses writes");
                Reject<InvalidDataException>(() => store.Delete(next.Info.Id), "another database format refuses deletion");
                Reject<InvalidDataException>(() => store.Latest(snapshot.Info.WorkspaceId), "another database format is not read");
                Reject<InvalidDataException>(() => store.LastSavedWorkspace(), "another database format has no last workspace");
                Check(Contents(file).SequenceEqual(before), "another database format stays unchanged");
            }
            Sql("PRAGMA user_version=3;");
            Check(store.Delete(next.Info.Id) && !store.Delete(next.Info.Id) && store.Latest(snapshot.Info.WorkspaceId)?.Info.Id == snapshot.Info.Id,
                "explicit deletion returns previous valid snapshot");

            var partial = Path.Combine(directory.FullName, "partial.db");
            using (var seed = new SqliteConnection($"Data Source={partial};Pooling=False"))
            {
                seed.Open();
                using var command = seed.CreateCommand();
                command.CommandText = "CREATE TABLE workspace_catalog (other TEXT)";
                command.ExecuteNonQuery();
                Reject<SqliteException>(() => new WorkspaceSnapshotStore(partial).Save(snapshot), "schema creation that cannot finish");
                command.CommandText = "SELECT count(*) + (SELECT user_version FROM pragma_user_version) FROM sqlite_schema";
                Check((long)command.ExecuteScalar()! == 1, "the schema is created as a whole or not at all");
            }
            Console.WriteLine("PASS typed snapshot validation, restore plans, SQLite round trip, other formats refused and failed writes");
        }
        directory.Remove();
    }

    // The raw connection above keeps the database open.
    private static byte[] Contents(string path)
    {
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var bytes = new byte[input.Length];
        input.ReadExactly(bytes);
        return bytes;
    }
}
