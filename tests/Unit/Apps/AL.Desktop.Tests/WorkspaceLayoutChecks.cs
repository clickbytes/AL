using System.Diagnostics.CodeAnalysis;
using AL.Desktop;
using AL.Workspaces;

internal static class WorkspaceLayoutChecks
{
    internal static void Run()
    {
        CheckPaneNavigationAndActions();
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

    private static void CheckPaneNavigationAndActions()
    {
        var a = new WorkspacePane(Guid.NewGuid(), Guid.NewGuid());
        var b = new WorkspacePane(Guid.NewGuid(), Guid.NewGuid());
        var c = new WorkspacePane(Guid.NewGuid(), Guid.NewGuid());
        var horizontal = new WorkspaceSplit(Guid.NewGuid(), WorkspaceAxis.Horizontal, 30, a, b);
        var layout = Restore(horizontal, a.PaneId);
        Check(layout.DirectionalNeighbor(a.PaneId, PaneDirection.Right) == b &&
            layout.DirectionalNeighbor(b.PaneId, PaneDirection.Left) == a &&
            layout.DirectionalNeighbor(a.PaneId, PaneDirection.Left) is null &&
            layout.DirectionalNeighbor(b.PaneId, PaneDirection.Right) is null,
            "horizontal directional neighbors and boundary blockers");
        var navigation = PanePalette.Navigation(a.PaneId, layout, layout.Root, _ => Task.CompletedTask, _ => Task.CompletedTask,
            () => Task.CompletedTask, () => Task.CompletedTask).ToArray();
        Check(navigation.Single(item => item.Id == WorkspaceActionIds.PaneFocus && item.Variant == "left")
                .UnavailableReason is not null &&
            navigation.Single(item => item.Id == WorkspaceActionIds.PaneFocus && item.Variant == "right")
                .UnavailableReason is null &&
            navigation.Where(item => item.Id == WorkspaceActionIds.PaneFocus).Select(item => item.Variant)
                .Order().SequenceEqual(new[] { "down", "left", "right", "up" }),
            "palette exposes stable directional IDs and blocked reasons");
        Check(VisiblePanes.Cycle(a, a.PaneId, false) is null &&
            VisiblePanes.Cycle(horizontal, a.PaneId, false) == b.PaneId &&
            VisiblePanes.Cycle(horizontal, b.PaneId, true) == a.PaneId &&
            VisiblePanes.Cycle(horizontal, c.PaneId, false) is null, "pane cycling needs a visible source and destination");

        Check(layout.TryResizeToward(a.PaneId, PaneDirection.Right, 5, out var wider) &&
            wider.Root is WorkspaceSplit { FirstPercent: 35 } &&
            layout.TryResizeToward(b.PaneId, PaneDirection.Left, 50, out var narrowest) &&
            narrowest.Root is WorkspaceSplit { FirstPercent: WorkspaceLayout.MinimumRatio } &&
            !layout.TryResizeToward(a.PaneId, PaneDirection.Up, 5, out _),
            "resize moves the nearest divider of that direction within its limits");

        var vertical = new WorkspaceSplit(Guid.NewGuid(), WorkspaceAxis.Vertical, 65, a, b);
        layout = Restore(vertical, b.PaneId);
        Check(layout.DirectionalNeighbor(a.PaneId, PaneDirection.Down) == b &&
            layout.DirectionalNeighbor(b.PaneId, PaneDirection.Up) == a &&
            layout.DirectionalNeighbor(a.PaneId, PaneDirection.Right) is null,
            "vertical direction and unequal ratio geometry");

        var t = new WorkspaceSplit(Guid.NewGuid(), WorkspaceAxis.Horizontal, 40, a,
            new WorkspaceSplit(Guid.NewGuid(), WorkspaceAxis.Vertical, 30, b, c));
        layout = Restore(t, b.PaneId);
        Check(layout.DirectionalNeighbor(a.PaneId, PaneDirection.Right) == c &&
            layout.DirectionalNeighbor(c.PaneId, PaneDirection.Left) == a,
            "T layout chooses greatest cross-axis overlap across a shared edge");

        var changed = new WorkspaceSplit(Guid.NewGuid(), WorkspaceAxis.Horizontal, 40, a,
            new WorkspaceSplit(Guid.NewGuid(), WorkspaceAxis.Vertical, 65, b, c));
        layout = Restore(changed, c.PaneId);
        Check(layout.TryEqualize(out var equalized) && equalized.ActivePaneId == c.PaneId &&
            equalized.Root is WorkspaceSplit { FirstPercent: 50, Second: WorkspaceSplit { FirstPercent: 50 } },
            "equalize every split and preserve active pane");
        Check(!equalized.TryEqualize(out var stable) && ReferenceEquals(equalized, stable),
            "equalize returns stable layout when already balanced");

        var carried = new WorkspacePane(Guid.NewGuid(), Guid.NewGuid());
        var stays = new WorkspacePane(Guid.NewGuid(), Guid.NewGuid());
        var other = new WorkspacePane(Guid.NewGuid(), Guid.NewGuid());
        var pair = Restore(new WorkspaceSplit(Guid.NewGuid(), WorkspaceAxis.Vertical, 50, stays, carried), carried.PaneId);
        Check(PaneToScreenMove.TryPlan(pair, carried.PaneId, Restore(other, other.PaneId), Guid.NewGuid(),
                out var remaining, out var joined) && remaining is { Panes.Count: 1 } && remaining.ActivePaneId == stays.PaneId &&
            joined.Panes.SequenceEqual(new[] { other, carried }) && joined.ActivePaneId == carried.PaneId,
            "a pane moves between the layouts of two screens with its session");
        Check(PaneToScreenMove.TryPlan(Restore(carried, carried.PaneId), carried.PaneId, Restore(other, other.PaneId),
                Guid.NewGuid(), out var emptied, out _) && emptied is null,
            "the only pane of a screen leaves nothing behind");
        var full = Restore(other, other.PaneId);
        for (var count = 1; count < WorkspaceLayout.MaximumPanes; count++)
            Check(full.TrySplit(full.ActivePaneId, new(Guid.NewGuid(), Guid.NewGuid()), Guid.NewGuid(),
                WorkspaceAxis.Vertical, 50, out full), "fill the destination screen");
        Check(!PaneToScreenMove.TryPlan(pair, carried.PaneId, full, Guid.NewGuid(), out _, out _),
            "a full screen takes no pane");

        var zoom = new PaneZoomState();
        var tab = Guid.NewGuid();
        zoom.Toggle(tab, c.PaneId);
        var displayed = zoom.Display(tab, layout);
        Check(displayed.Panes.Count == 1 && displayed.Panes[0] == c && layout.Root == changed,
            "zoom projects one pane without changing saved topology or ratios");
        zoom.Toggle(tab, c.PaneId);
        Check(ReferenceEquals(zoom.Display(tab, layout), layout), "zoom toggles back to saved layout");
        zoom.Toggle(tab, c.PaneId);
        zoom.ClearForViewChange(Guid.NewGuid());
        Check(ReferenceEquals(zoom.Display(tab, layout), layout), "zoom clears when switching tabs");

        void CheckInvalidated(WorkspaceLayout next, string reason)
        {
            zoom.Toggle(tab, c.PaneId);
            Check(ReferenceEquals(zoom.Display(tab, next), next) && ReferenceEquals(zoom.Display(tab, layout), layout),
                $"zoom clears after {reason} and cannot reappear when selecting the original pane");
        }
        Check(layout.TryActivate(b.PaneId, out var focused), "select another pane");
        CheckInvalidated(focused, "focus change");
        Check(layout.TryClose(c.PaneId, out var removed), "close zoomed pane");
        CheckInvalidated(removed, "removal");
        Check(layout.TrySplit(c.PaneId, new WorkspacePane(Guid.NewGuid(), null), Guid.NewGuid(),
            WorkspaceAxis.Horizontal, 50, out var expanded), "split zoomed pane");
        CheckInvalidated(expanded, "split");

        Check(WorkspaceActionTarget.IsCurrent(layout, layout, c.PaneId) &&
            !WorkspaceActionTarget.IsCurrent(layout, equalized, c.PaneId) &&
            !WorkspaceActionTarget.IsCurrent(layout, layout, Guid.NewGuid()),
            "captured command target blocks after layout replacement or pane removal");
    }

    private static WorkspaceLayout Restore(WorkspaceNode root, Guid active)
    {
        if (!WorkspaceLayout.TryRestore(root, active, out var layout))
            throw new InvalidOperationException("Test layout should restore.");
        return layout;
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
