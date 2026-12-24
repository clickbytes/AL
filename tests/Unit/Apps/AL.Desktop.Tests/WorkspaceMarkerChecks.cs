using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Controls;
using Microsoft.Data.Sqlite;

namespace AL.Desktop;

// Invoke from the desktop unit executable when exercising marker persistence.
internal static class WorkspaceMarkerChecks
{
    internal static void RebindSession()
    {
        var tabs = new WorkspaceTabs();
        var original = new SessionInfo(Guid.NewGuid(), "ssh", 1, 1, 1, true, true);
        tabs.Sync([original], original.Id);
        var view = tabs.Views.Single();
        var replacement = new SessionInfo(Guid.NewGuid(), "ssh", 2, 2, 1, true, false);

        Check(tabs.RebindSession(view.ViewId, original.Id, replacement.Id), "A failed SSH screen was not rebound.");
        Check(tabs.FindView(view.ViewId)?.SessionId == replacement.Id, "Rebinding changed or lost the screen identity.");
        Check(!tabs.RebindSession(view.ViewId, original.Id, Guid.NewGuid()), "A stale failed-session binding was accepted.");
        Check(!tabs.RebindSession(view.ViewId, replacement.Id, replacement.Id), "A duplicate session binding was accepted.");
    }

    // Opening the saved layouts creates the context that later automatic saves use.
    private static void CheckHistoryKeepsMarker()
    {
        var id = Guid.NewGuid();
        var pane = new WorkspacePaneSnapshot(Guid.NewGuid(), "cmd");
        var tab = new WorkspaceTabSnapshot(Guid.NewGuid(), pane.Id, pane);
        var latest = new WorkspaceSnapshot(
            new(Guid.NewGuid(), id, DateTimeOffset.UtcNow, null, WorkspaceSnapshotKind.Automatic,
                WorkspaceSnapshot.CurrentSchemaVersion),
            [new(Guid.NewGuid(), WorkspaceWindowMode.Normal, "Carbon", tab.Id, [tab], MarkerId: "package")]);
        WorkspaceContext? opened = null;
        var coordinator = new WorkspaceOpenCoordinator(
            (_, _) => Task.FromResult<(WorkspaceSnapshot?, string?)>((latest, "Named")),
            (_, _) => false, context => opened = context,
            _ => throw new InvalidOperationException("History does not attach."),
            (_, _, _, _) => throw new InvalidOperationException("History does not resume."));
        coordinator.OpenAsync(id, history: true, () => false).GetAwaiter().GetResult();
        Check(opened?.SessionMarkerId == "package", "opening the saved layouts lost the session marker");
    }

    internal static void Run()
    {
        CheckHistoryKeepsMarker();
        var tabs = new WorkspaceTabs();
        var firstView = Guid.NewGuid();
        var secondView = Guid.NewGuid();
        tabs.AddRestoredView(secondView); // Reordered relative to saved order.
        tabs.AddRestoredView(firstView);
        var firstSaved = Guid.NewGuid();
        var secondSaved = Guid.NewGuid();
        var map = new WindowSnapshotMap();
        map.Add(firstView, firstSaved);
        map.Add(secondView, secondSaved);
        map.SetMarkerId(firstView, "tests");
        map.SetMarkerId(secondView, "logs");

        var layouts = new Dictionary<Guid, WorkspaceLayout>
        {
            [firstView] = Layout(firstView),
            [secondView] = Layout(secondView)
        };
        var names = new Dictionary<Guid, string>
        {
            [firstView] = "Duplicate",
            [secondView] = "Duplicate"
        };
        var visible = new WorkspaceScreenSplit(WorkspaceSplitAxis.Horizontal, 50,
            new WorkspaceScreenLeaf(firstView), new WorkspaceScreenLeaf(secondView));
        var captured = map.Capture(tabs, layouts, names, visible, secondView, WindowState.Normal, "Carbon",
            _ => new PaneSnapshotBinding("cmd", null, null, null), "package")
            ?? throw new InvalidOperationException("Marker fixture did not capture.");

        Check(captured.MarkerId == "package", "session marker captured");
        Check(captured.Tabs.Single(tab => tab.Id == firstSaved) is { MarkerId: "tests", DisplayName: "Duplicate" } &&
            captured.Tabs.Single(tab => tab.Id == secondSaved) is { MarkerId: "logs", DisplayName: "Duplicate" },
            "duplicate screen names retain markers by stable snapshot ID");
        Check(captured.ActiveTabId == secondSaved &&
            WorkspaceScreenLayoutOperations.Leaves(captured.ScreenLayout!).SequenceEqual([firstSaved, secondSaved]),
            "reordered screens preserve identity in active and visible layout mappings");

        // Simulate closing the original window and reopening the saved window with new live view IDs.
        var restoredTabs = new WorkspaceTabs();
        var reopenedFirst = Guid.NewGuid();
        var reopenedSecond = Guid.NewGuid();
        restoredTabs.AddRestoredView(reopenedSecond);
        restoredTabs.AddRestoredView(reopenedFirst);
        var reopened = new WindowSnapshotMap();
        reopened.Add(reopenedFirst, firstSaved);
        reopened.Add(reopenedSecond, secondSaved);
        reopened.SetMarkerId(reopenedFirst, captured.Tabs.Single(tab => tab.Id == firstSaved).MarkerId);
        reopened.SetMarkerId(reopenedSecond, captured.Tabs.Single(tab => tab.Id == secondSaved).MarkerId);
        var restoredVisible = reopened.MapVisible(restoredTabs, captured.ScreenLayout!);
        Check(restoredVisible is not null &&
            WorkspaceScreenLayoutOperations.Leaves(restoredVisible).SequenceEqual([reopenedFirst, reopenedSecond]) &&
            reopened.MarkerId(reopenedFirst) == "tests" && reopened.MarkerId(reopenedSecond) == "logs",
            "new window IDs restore mapped layout and per-screen markers");

        reopened.SetMarkerId(reopenedFirst, null);
        Check(reopened.MarkerId(reopenedFirst) is null && reopened.MarkerId(reopenedSecond) == "logs",
            "clearing one marker leaves the other screen intact");
        var afterClear = reopened.Capture(restoredTabs, new Dictionary<Guid, WorkspaceLayout>
            {
                [reopenedFirst] = Layout(reopenedFirst),
                [reopenedSecond] = Layout(reopenedSecond)
            }, new Dictionary<Guid, string> { [reopenedFirst] = "Duplicate", [reopenedSecond] = "Duplicate" },
            restoredVisible, reopenedFirst, WindowState.Normal, "Carbon", _ => new PaneSnapshotBinding("cmd", null, null, null));
        Check(afterClear is { } cleared && cleared.Tabs.Single(tab => tab.Id == firstSaved).MarkerId is null &&
            cleared.Tabs.Single(tab => tab.Id == secondSaved).MarkerId == "logs",
            "clear is persisted without affecting a duplicate-named screen");
        reopened.SetMarkerId(reopenedFirst, "legacy-custom-preset");
        var unknown = WorkspaceMarkerCatalog.Resolve(reopened.MarkerId(reopenedFirst));
        var afterUnknown = reopened.Capture(restoredTabs, new Dictionary<Guid, WorkspaceLayout>
            {
                [reopenedFirst] = Layout(reopenedFirst),
                [reopenedSecond] = Layout(reopenedSecond)
            }, new Dictionary<Guid, string> { [reopenedFirst] = "Duplicate", [reopenedSecond] = "Duplicate" },
            restoredVisible, reopenedFirst, WindowState.Normal, "Carbon", _ => new PaneSnapshotBinding("cmd", null, null, null));
        Check(unknown.Id.Length == 0 && reopened.MarkerId(reopenedFirst) == "legacy-custom-preset" &&
            afterUnknown?.Tabs.Single(tab => tab.Id == firstSaved).MarkerId == "legacy-custom-preset",
            "unknown presets render neutral without erasing saved identity");
        reopened.Remove(reopenedFirst);
        Check(reopened.MarkerId(reopenedFirst) is null, "closing a screen clears its in-memory marker");

        var savedLayout = new WorkspaceSnapshot(
            new(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, null, WorkspaceSnapshotKind.Automatic,
                WorkspaceSnapshot.CurrentSchemaVersion),
            [captured]);
        var directory = Directory.CreateTempSubdirectory("al-marker-check-");
        try
        {
            var store = new WorkspaceSnapshotStore(Path.Combine(directory.FullName, "workspace.db"));
            store.Save(savedLayout);
            using (var connection = new SqliteConnection($"Data Source={Path.Combine(directory.FullName, "workspace.db")}"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "UPDATE workspace_snapshots SET schema_version=3,payload=CAST(json_remove(payload,'$.windows[0].markerId','$.windows[0].tabs[0].markerId','$.windows[0].tabs[1].markerId') AS BLOB) WHERE id=$id";
                command.Parameters.AddWithValue("$id", savedLayout.Info.Id.ToString("D"));
                command.ExecuteNonQuery();
            }
            var old = store.Load(savedLayout.Info.Id);
            Check(old?.Info.SchemaVersion == 3 && old.Windows.Single().MarkerId is null &&
                old.Windows.Single().Tabs.All(tab => tab.MarkerId is null), "pre-v4 snapshot reads without marker fields");

            var inconsistent = savedLayout with
            {
                Windows = [captured, captured with { Id = Guid.NewGuid(), MarkerId = "different" }]
            };
            ExpectInvalid(() => store.Save(inconsistent), "v4 rejects disagreeing session markers across windows");
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            directory.Delete(recursive: true);
        }
    }

    private static WorkspaceLayout Layout(Guid screen)
    {
        var pane = new WorkspacePane(Guid.NewGuid(), screen);
        return WorkspaceLayout.TryRestore(pane, pane.PaneId, out var layout)
            ? layout : throw new InvalidOperationException("Marker fixture layout is invalid.");
    }

    private static void Check(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
    }

    private static void ExpectInvalid(Action action, string reason)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException(reason);
    }
}
