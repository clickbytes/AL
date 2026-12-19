using System.Diagnostics.CodeAnalysis;
using AL.Desktop;
using AL.Workspaces;

internal static class WorkspaceLayoutChecks
{
    internal static void Run()
    {
        var first = new WorkspacePane(Guid.NewGuid(), Guid.NewGuid());
        var second = new WorkspacePane(Guid.NewGuid(), first.SessionId);
        var third = new WorkspacePane(Guid.NewGuid(), Guid.NewGuid());
        var fourth = new WorkspacePane(Guid.NewGuid(), Guid.NewGuid());
        var rootSplit = Guid.NewGuid();
        var leftSplit = Guid.NewGuid();
        var rightSplit = Guid.NewGuid();

        Check(WorkspaceLayout.TryRestore(first, first.PaneId, out var one), "restore first pane");
        Check(!one.TryClose(first.PaneId, out var unchanged) && ReferenceEquals(one, unchanged), "last pane stays in tab");
        Check(one.TrySplit(first.PaneId, second, rootSplit, WorkspaceAxis.Horizontal, 50, out var two), "split horizontally");
        Check(two.TrySplit(first.PaneId, third, leftSplit, WorkspaceAxis.Vertical, 45, out var three), "split left vertically");
        Check(three.TrySplit(second.PaneId, fourth, rightSplit, WorkspaceAxis.Vertical, 55, out var grid), "split right vertically");
        Check(grid.Panes.SequenceEqual([first, third, second, fourth]) && grid.ActivePaneId == fourth.PaneId,
            "2×2 traversal and active pane");
        Check(grid.Panes.Count(pane => pane.SessionId == first.SessionId) == 2, "duplicate session across panes");
        Check(one.Panes.Count == 1 && two.Panes.Count == 2 && two.ActivePaneId == second.PaneId, "previous layouts immutable");
        Check(grid.Neighbor(third.PaneId, WorkspaceAxis.Vertical, false) == first &&
            grid.Neighbor(first.PaneId, WorkspaceAxis.Horizontal, true) == second &&
            grid.Neighbor(first.PaneId, WorkspaceAxis.Vertical, false) is null, "directional sibling navigation");

        var extra = new WorkspacePane(Guid.NewGuid(), Guid.NewGuid());
        Check(!grid.TrySplit(first.PaneId, extra, Guid.NewGuid(), WorkspaceAxis.Horizontal, 50, out unchanged) &&
            ReferenceEquals(grid, unchanged), "fifth pane rejected");
        Check(!two.TrySplit(first.PaneId, first, Guid.NewGuid(), WorkspaceAxis.Horizontal, 50, out unchanged) &&
            ReferenceEquals(two, unchanged), "duplicate pane ID rejected");
        Check(!two.TrySplit(first.PaneId, extra, first.PaneId, WorkspaceAxis.Horizontal, 50, out unchanged) &&
            ReferenceEquals(two, unchanged), "split ID cannot collide with pane ID");
        Check(!grid.TryResize(rootSplit, 9, out unchanged) && ReferenceEquals(grid, unchanged), "resize lower bound");
        Check(!grid.TryResize(rootSplit, 91, out unchanged) && ReferenceEquals(grid, unchanged), "resize upper bound");
        Check(grid.TryResize(leftSplit, 10, out var resized) &&
            resized.Root is WorkspaceSplit { First: WorkspaceSplit { FirstPercent: 10 } } &&
            grid.Root is WorkspaceSplit { First: WorkspaceSplit { FirstPercent: 45 } }, "resize changes only new branch");

        Check(resized.TrySwap(first.PaneId, fourth.PaneId, out var swapped) &&
            swapped.Panes.SequenceEqual([fourth, third, second, first]) && swapped.ActivePaneId == fourth.PaneId,
            "swap keeps pane identities and active pane");
        Check(swapped.TryMove(fourth.PaneId, second.PaneId, Guid.NewGuid(), WorkspaceAxis.Horizontal, 90, false, out var moved) &&
            moved.Panes.SequenceEqual([third, second, fourth, first]) && moved.ActivePaneId == fourth.PaneId,
            "move collapses empty source branch and reinserts original pane");
        Check(!moved.TryMove(fourth.PaneId, fourth.PaneId, Guid.NewGuid(), WorkspaceAxis.Horizontal, 50, true, out unchanged) &&
            ReferenceEquals(moved, unchanged), "self move rejected atomically");
        Check(moved.TryClose(fourth.PaneId, out var closed) && closed.ActivePaneId == second.PaneId &&
            closed.Panes.SequenceEqual([third, second, first]), "closing active pane focuses nearest sibling");
        Check(closed.TryActivate(first.PaneId, out var activated) && activated.ActivePaneId == first.PaneId &&
            ReferenceEquals(closed.Root, activated.Root), "activation reuses the tree");

        Check(WorkspaceLayout.TryRestore(moved.Root, moved.ActivePaneId, out var restored) &&
            restored.Panes.SequenceEqual(moved.Panes), "restored tree retains pane identities and order");
        Check(!WorkspaceLayout.TryRestore(moved.Root, extra.PaneId, out _), "invalid active pane rejected");
        Check(!WorkspaceLayout.TryRestore(new WorkspaceSplit(Guid.NewGuid(), WorkspaceAxis.Horizontal, 50, first, first),
            first.PaneId, out _), "duplicate restored identity rejected");
        Check(!WorkspaceLayout.TryRestore(new WorkspaceSplit(Guid.NewGuid(), (WorkspaceAxis)999, 50, first, second),
            first.PaneId, out _), "invalid restored axis rejected");
        Check(!WorkspaceLayout.TryRestore(new WorkspaceSplit(Guid.NewGuid(), WorkspaceAxis.Horizontal, 50, grid.Root, extra),
            first.PaneId, out _), "oversized persisted tree rejected");
        CheckSnapshotMapping(two, first, second, rootSplit);
        Console.WriteLine("PASS immutable workspace tree, split, move, swap, focus, collapse and restore");
    }

    private static void CheckSnapshotMapping(WorkspaceLayout layout, WorkspacePane first, WorkspacePane second, Guid splitId)
    {
        var metadata = new WorkspaceSnapshotInfo(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, null,
            WorkspaceSnapshotKind.Automatic, WorkspaceSnapshot.CurrentSchemaVersion);
        var windowId = Guid.NewGuid();
        var tabId = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var session = first.SessionId!.Value;
        var snapshot = PaneWorkspaceSnapshotMapper.Capture(metadata, windowId, tabId, WorkspaceWindowMode.Maximized, "Midnight",
            layout, pane => pane == first ? new("cmd", "workspace-root", 18, owner) : new("powershell", null, null, owner));
        var window = snapshot.Windows.Single();
        var tab = window.Tabs.Single();
        Check(window.Id == windowId && window.ActiveTabId == tabId && window.Mode == WorkspaceWindowMode.Maximized &&
            window.ThemeId == "Midnight" && tab.Id == tabId && tab.ActivePaneId == second.PaneId, "capture window, tab and active pane");
        Check(tab.Root is WorkspaceSplitSnapshot { Axis: WorkspaceSplitAxis.Horizontal, FirstPercent: 50,
            First: WorkspacePaneSnapshot { ProfileId: "cmd", WorkingDirectoryId: "workspace-root", FontSizeDip: 18 } } captured &&
            captured.Id == splitId && captured.First.Id == first.PaneId && captured.Second.Id == second.PaneId,
            "capture exact topology and pane profile/style metadata");

        var profiles = new HashSet<string> { "cmd", "powershell" };
        var themes = new HashSet<string> { "Midnight" };
        var inventory = new WorkspaceOwnerInventory(owner, new HashSet<Guid> { session }, new HashSet<Guid>());
        var livePlan = WorkspaceRestorePlanner.Plan(snapshot, profiles, themes, inventory);
        var live = PaneWorkspaceSnapshotMapper.Restore(tab, livePlan);
        Check(live.Root == layout.Root && live.ActivePaneId == layout.ActivePaneId, "live restore keeps distinct panes of same session");

        var unavailable = PaneWorkspaceSnapshotMapper.Restore(tab, WorkspaceRestorePlanner.Plan(snapshot, profiles, themes, null));
        Check(unavailable.Panes.All(pane => pane.SessionId is null) && unavailable.ActivePaneId == second.PaneId &&
            unavailable.Root is WorkspaceSplit { FirstPercent: 50 } unresolved && unresolved.SplitId == splitId,
            "unavailable owner keeps structure and no session identifiers");
        Check(!WorkspaceLayout.TryRestore(first with { SessionId = Guid.Empty }, first.PaneId, out _), "empty session ID rejected");
        Check(!unavailable.TryBind(first.PaneId, Guid.Empty, out var unchanged) && ReferenceEquals(unavailable, unchanged),
            "empty bind leaves layout unchanged");
        Check(!unavailable.TryBind(Guid.NewGuid(), session, out unchanged) && ReferenceEquals(unavailable, unchanged),
            "absent bind leaves layout unchanged");
        Check(unavailable.TryBind(first.PaneId, session, out var bound) && bound.ActivePaneId == unavailable.ActivePaneId &&
            bound.Root is WorkspaceSplit { FirstPercent: 50, First: WorkspacePane attached, Second: WorkspacePane placeholder } &&
            attached == first && placeholder.SessionId is null && placeholder.PaneId == second.PaneId,
            "explicit new session binds only requested placeholder and preserves active pane");
        Check(!bound.TryBind(first.PaneId, Guid.NewGuid(), out unchanged) && ReferenceEquals(bound, unchanged),
            "already bound pane rejects replacement");

        var mismatched = livePlan.ToArray();
        mismatched[0] = mismatched[0] with { LiveAttachment = new WorkspaceSessionLink(owner, Guid.NewGuid()) };
        try { _ = PaneWorkspaceSnapshotMapper.Restore(tab, mismatched); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Mismatched live restore binding should be rejected.");
    }

    private static void Check([DoesNotReturnIf(false)] bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException(description);
    }
}
