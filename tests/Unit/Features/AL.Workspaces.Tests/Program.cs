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
var window = new WorkspaceWindowSnapshot(Guid.NewGuid(), WorkspaceWindowMode.Maximized, "Midnight", tab.Id, [tab], MarkerId: "package");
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

var directory = Directory.CreateTempSubdirectory("al-workspaces-test-");
try
{
    var budgets = new WorkspaceBudgetStore(Path.Combine(directory.FullName, "budgets.db"));
    Check(budgets.Load().Count == 0, "missing budget store");
    var budgetLink = new WorkspaceSessionLink(owner, session);
    budgets.Save(owner, new(" Project ", 880, new Dictionary<Guid, int> { [tab.Id] = 123 })
        { Terminals = new Dictionary<WorkspaceSessionLink, int> { [budgetLink] = 75 } });
    budgets.Save(session, WorkspaceBudget.Empty);
    var budgetPath = Path.Combine(directory.FullName, "budgets.db");
    using (var legacy = new SqliteConnection($"Data Source={budgetPath};Pooling=False"))
    {
        legacy.Open();
        using var scopes = legacy.CreateCommand();
        scopes.CommandText = "SELECT scope FROM workspace_budgets WHERE scope <> ''";
        using var rows = scopes.ExecuteReader();
        Check(rows.Read() && Guid.Parse(rows.GetString(0)) == tab.Id && !rows.Read(), "legacy readers see only screen GUID scopes");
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
    Reject<SqliteException>(() => store.Save(snapshot), "duplicate identifier must not overwrite an existing snapshot");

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
    var previousVersion = Guid.NewGuid();
    var legacyPane = first with { ConnectionProfileId = null, ConnectionDestination = null };
    var legacyBranch = branch with { First = legacyPane };
    var legacyTab = tab with { Root = legacyBranch, MarkerId = null };
    AddUnreadable(previousVersion, 2, "CAST(json_remove(payload,'$.windows[0].markerId','$.windows[0].tabs[0].markerId','$.windows[0].tabs[0].root.first.connectionProfileId','$.windows[0].tabs[0].root.first.connectionDestination') AS BLOB)");
    Check(store.Load(previousVersion)?.Windows.Single().Tabs.Single() == legacyTab, "read existing v2 screen payload without SSH metadata");
    Sql($"DELETE FROM workspace_snapshots WHERE id='{previousVersion:D}'");
    AddUnreadable(previousVersion, 3, "CAST(json_remove(payload,'$.windows[0].markerId','$.windows[0].tabs[0].markerId','$.windows[0].tabs[0].root.first.connectionProfileId','$.windows[0].tabs[0].root.first.connectionDestination') AS BLOB)");
    Check(store.Load(previousVersion)?.Windows.Single().Tabs.Single() == legacyTab, "read existing v3 screen and pane names without SSH metadata");
    Sql($"DELETE FROM workspace_snapshots WHERE id='{previousVersion:D}'");
    AddUnreadable(previousVersion, 4, "CAST(json_remove(payload,'$.windows[0].tabs[0].root.first.connectionProfileId','$.windows[0].tabs[0].root.first.connectionDestination') AS BLOB)");
    Check(store.Load(previousVersion)?.Windows.Single().Tabs.Single() == tab with { Root = legacyBranch }, "read existing v4 marker payload without SSH metadata");
    Sql($"DELETE FROM workspace_snapshots WHERE id='{previousVersion:D}'");
    var namedId = Guid.NewGuid();
    var namedTab = legacyTab with { DisplayName = "Backend", Root = legacyBranch with { First = legacyPane with { DisplayName = "Build" } } };
    store.Save(snapshot with { Info = snapshot.Info with { Id = namedId }, Windows = [window with { Tabs = [namedTab] }] });
    Check(store.Load(namedId)?.Windows.Single().Tabs.Single() == namedTab, "screen and pane aliases round trip");
    Sql($"DELETE FROM workspace_snapshots WHERE id='{namedId:D}'");
    Reject<InvalidDataException>(() => store.Save(snapshot with
    {
        Windows = [window with { Tabs = [tab with { DisplayName = "Unsafe\nname" }] }]
    }), "reject multiline screen names");
    Console.WriteLine("PASS v2 read, v3 screen and pane names, invalid label rejection");
    var future = Guid.NewGuid();
    var corrupt = Guid.NewGuid();
    var oversized = Guid.NewGuid();
    var duplicate = Guid.NewGuid();
    AddUnreadable(future, 99, "payload");
    AddUnreadable(corrupt, 1, "X'00'");
    AddUnreadable(oversized, 1, "zeroblob(262145)");
    AddUnreadable(duplicate, 1, """
        CAST(replace(CAST(payload AS TEXT), '"themeId":"Midnight"', '"themeId":"Carbon","themeId":"Midnight"') AS BLOB)
        """);
    Check(store.List(snapshot.Info.WorkspaceId).Count == 5 && store.Load(future) is null &&
        store.Load(corrupt) is null && store.Load(oversized) is null && store.Load(duplicate) is null &&
        store.LatestCompatible(snapshot.Info.WorkspaceId)?.Info.Id == snapshot.Info.Id,
        "newer, corrupt and oversized records remain listed but do not replace the last valid snapshot");

    var next = snapshot with { Info = snapshot.Info with { Id = Guid.NewGuid(), CreatedUtc = snapshot.Info.CreatedUtc.AddSeconds(1) } };
    Sql("""
        DROP INDEX workspace_snapshots_latest;
        DROP TABLE workspace_catalog;
        PRAGMA user_version=1;
        CREATE TRIGGER reject_snapshot BEFORE INSERT ON workspace_snapshots BEGIN
            SELECT RAISE(ABORT, 'simulated failed write');
        END;
        """);
    Reject<SqliteException>(() => store.Save(next), "forced write failure after migration");
    Check(Scalar("PRAGMA user_version") == 1 &&
        Scalar("SELECT count(*) FROM sqlite_schema WHERE name='workspace_snapshots_latest'") == 0 &&
        store.LatestCompatible(snapshot.Info.WorkspaceId)?.Info.Id == snapshot.Info.Id,
        "failed save rolls back migration, retains prior row and permits recovery reads");
    Sql("DROP TRIGGER reject_snapshot;");
    store.Save(next);
    Check(Scalar("PRAGMA user_version") == 3 && store.LatestCompatible(snapshot.Info.WorkspaceId)?.Info.Id == next.Info.Id,
        "migration retry and save commit together");

    Sql("PRAGMA user_version=99;");
    Reject<InvalidDataException>(() => store.Save(next), "future database schema stays read-only");
    Reject<InvalidDataException>(() => store.Delete(next.Info.Id), "future database schema refuses deletion");
    Check(Scalar("PRAGMA user_version") == 99 && store.Load(next.Info.Id) is not null, "future schema preserves readable record");
    Sql("PRAGMA user_version=3;");
    Check(store.Delete(next.Info.Id) && !store.Delete(next.Info.Id) && store.LatestCompatible(snapshot.Info.WorkspaceId)?.Info.Id == snapshot.Info.Id,
        "explicit deletion returns previous valid snapshot");
    Console.WriteLine("PASS typed snapshot validation, restore plans, SQLite round trip and rollback of incompatible or failed writes");
}
finally { directory.Delete(recursive: true); }

WorkspaceAttachChecks.Run();
WorkspaceCatalogChecks.Run();
WorkspaceProjectChecks.Run();
AgentHistoryStorageChecks.Run();
SqliteFailureChecks.Run();
BudgetTransactionChecks.Run();
ScreenLayoutChecks.Run();
await ResumeSqliteChecks.RunAsync();
WorkspaceBudgetPlanChecks.Run();
WorkspaceAgentProfileChecks.Run();

sealed record UnknownWorkspaceNode(Guid Id) : WorkspaceNodeSnapshot(Id);
