using AL.Workspaces;
using Microsoft.Data.Sqlite;

static void Check(bool success, string reason)
{
    if (!success) throw new InvalidOperationException(reason);
}

static void Reject<T>(Action action, string reason) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new InvalidOperationException(reason);
}

var owner = Guid.NewGuid();
var session = Guid.NewGuid();
var connectionId = Guid.NewGuid();
var first = new WorkspacePaneSnapshot(Guid.NewGuid(), "cmd", "workspace-root", 18, new(owner, session),
    ConnectionProfileId: connectionId, ConnectionDestination: "dev@host.example:2222");
var second = new WorkspacePaneSnapshot(Guid.NewGuid(), "cmd");
var branch = new WorkspaceSplitSnapshot(Guid.NewGuid(), WorkspaceSplitAxis.Horizontal, 45, first, second);
var repeatedLinkPane = first with { Id = Guid.NewGuid() };
var orderedTree = new WorkspaceSplitSnapshot(Guid.NewGuid(), WorkspaceSplitAxis.Horizontal, 60, first,
    new WorkspaceSplitSnapshot(Guid.NewGuid(), WorkspaceSplitAxis.Vertical, 50, repeatedLinkPane, second));
Check(orderedTree.EnumeratePanes().SequenceEqual([first, repeatedLinkPane, second]),
    "pane traversal preserves first-before-second order and repeated pane entries");
Check(orderedTree.EnumeratePanes().Count(pane => pane.Session == first.Session) == 2,
    "pane traversal preserves repeated session links");
var unknownNode = new UnknownWorkspaceNode(Guid.NewGuid());
Reject<InvalidDataException>(() => unknownNode.EnumeratePanes().ToArray(),
    "strict pane traversal rejects unknown nodes");
var tolerantTree = new WorkspaceSplitSnapshot(Guid.NewGuid(), WorkspaceSplitAxis.Horizontal, 50, unknownNode, first);
Check(tolerantTree.EnumeratePanes(ignoreUnknownNodes: true).SequenceEqual([first]),
    "tolerant pane traversal skips unknown nested nodes");
var tab = new WorkspaceTabSnapshot(Guid.NewGuid(), second.Id, branch, MarkerId: "tests");
var dock = new WorkspaceDockSnapshot(345, true, false, 62, new("assistant", ["assistant", "details"]),
    new("files", ["problems", "watch", "files", "sessions"]), LowerActive: true);
var window = new WorkspaceWindowSnapshot(Guid.NewGuid(), WorkspaceWindowMode.Maximized, "Midnight", tab.Id, [tab], MarkerId: "package", Dock: dock);
var snapshot = new WorkspaceSnapshot(new(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, "Review", WorkspaceSnapshotKind.Named, WorkspaceSnapshot.CurrentSchemaVersion), [window]);

var profiles = new HashSet<string>(StringComparer.Ordinal) { "cmd" };
var themes = new HashSet<string>(StringComparer.Ordinal) { "Midnight" };
var live = new WorkspaceOwnerInventory(owner, new HashSet<Guid> { session }, new HashSet<Guid>());
Check(WorkspaceRestorePlanner.Plan(snapshot, profiles, themes, live) is
    [{ Status: WorkspaceRestoreStatus.AttachAvailable, LiveAttachment: not null }, { Status: WorkspaceRestoreStatus.Unbound }],
    "live and placeholder plans remain distinct");
Check(WorkspaceRestorePlanner.Plan(snapshot, profiles, themes, null, first.Id) is
    [{ Status: WorkspaceRestoreStatus.Unknown, LiveAttachment: null }], "unavailable owner stays unknown");
Check(WorkspaceRestorePlanner.Plan(snapshot, profiles, themes, live with { Generation = Guid.NewGuid() }, first.Id) is
    [{ Status: WorkspaceRestoreStatus.OwnerChanged, LiveAttachment: null }], "replacement owner does not receive a live attach");
Check(WorkspaceRestorePlanner.Plan(snapshot, profiles, themes, live with { ClosedSessions = new HashSet<Guid> { session } }, first.Id) is
    [{ Status: WorkspaceRestoreStatus.Closed, LiveAttachment: null }], "closed sessions do not attach");
Reject<InvalidDataException>(() => WorkspaceRestorePlanner.Plan(snapshot, new HashSet<string>(), themes, null), "unknown profile");
// A window that follows the settings has no theme of its own: it is saved without one and restored without one.
var following = snapshot with { Info = snapshot.Info with { Id = Guid.NewGuid(), WorkspaceId = Guid.NewGuid() }, Windows = [window with { ThemeId = null }] };
Check(WorkspaceRestorePlanner.Plan(following, profiles, new HashSet<string>(), live).Count == 2,
    "a window without a theme needs no theme of the desktop");
Reject<InvalidDataException>(() => WorkspaceRestorePlanner.Plan(snapshot with { Windows = [window with { ThemeId = "" }] },
    profiles, themes, live), "an empty theme id is not a missing one");
foreach (var invalid in new[]
{
    dock with { Width = 12 }, dock with { Width = 601 }, dock with { SplitPercent = 29 }, dock with { SplitPercent = 71 },
    dock with { Upper = null! }, dock with { Upper = dock.Upper with { Tabs = null! } },
    dock with { Lower = dock.Lower! with { Tabs = [] } },
    dock with { Upper = dock.Upper with { Selected = "files" } },
    dock with { Upper = dock.Upper with { Tabs = ["assistant", null!] } },
    dock with { Upper = dock.Upper with { Tabs = ["assistant", ""] } },
    dock with { Upper = dock.Upper with { Tabs = ["assistant", "Details"] } },
    dock with { Upper = dock.Upper with { Tabs = ["assistant", "my view"] } },
    dock with { Upper = dock.Upper with { Tabs = ["assistant", new string('a', 33)] } },
    dock with { Upper = dock.Upper with { Tabs = ["assistant", "assistant"] } },
    dock with { Lower = dock.Lower! with { Tabs = [.. dock.Lower.Tabs, "details"] } },
    dock with { Lower = null }
})
    Reject<InvalidDataException>(() => WorkspaceRestorePlanner.Plan(snapshot with { Windows = [window with { Dock = invalid }] },
        profiles, themes, live), "invalid dock size, groups, tabs or selection");
// Which tools exist is for the window that restores the dock: any well formed name keeps the layout valid.
var foreign = dock with { Upper = new("git.history", ["git.history", new string('z', 32)]), Lower = null, LowerActive = false };
Check(WorkspaceRestorePlanner.Plan(snapshot with { Windows = [window with { Dock = foreign }] }, profiles, themes, live).Count == 2,
    "unknown and missing dock views do not reject a layout");

var directory = TestFolder.Create("al-workspaces-test-");
{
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
    foreignStore.Save(snapshot with { Windows = [window with { Dock = foreign }] });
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

// The raw connection above keeps the database open.
static byte[] Contents(string path)
{
    using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
    var bytes = new byte[input.Length];
    input.ReadExactly(bytes);
    return bytes;
}

WorkspaceAttachChecks.Run();
WorkspaceCatalogChecks.Run();
WorkspaceProjectChecks.Run();
AgentHistoryStorageChecks.Run();
SqliteFailureChecks.Run();
BudgetTransactionChecks.Run();
ScreenLayoutChecks.Run();
WorkspaceBudgetPlanChecks.Run();
WorkspaceAgentProfileChecks.Run();

sealed record UnknownWorkspaceNode(Guid Id) : WorkspaceNodeSnapshot(Id);
