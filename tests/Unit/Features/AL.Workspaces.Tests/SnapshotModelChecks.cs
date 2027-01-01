using AL.Workspaces;
using static SnapshotFixture;

internal static class SnapshotModelChecks
{
    internal static void Traversal(SnapshotFixture fixture)
    {
        var session = fixture.Session;
        var first = fixture.First;
        var second = fixture.Second;
        var repeatedLinkPane = fixture.RepeatedLinkPane;
        var orderedTree = fixture.OrderedTree;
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
    }

    internal static void RestorePlans(SnapshotFixture fixture)
    {
        var owner = fixture.Owner;
        var session = fixture.Session;
        var first = fixture.First;
        var dock = fixture.Dock;
        var window = fixture.Window;
        var snapshot = fixture.Snapshot;
        var profiles = fixture.Profiles;
        var themes = fixture.Themes;
        var live = fixture.Live;
        var following = fixture.Following;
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
        Check(WorkspaceRestorePlanner.Plan(snapshot with { Windows = [window with { Dock = fixture.Foreign }] }, profiles,
            themes, live).Count == 2, "unknown and missing dock views do not reject a layout");
    }

    private sealed record UnknownWorkspaceNode(Guid Id) : WorkspaceNodeSnapshot(Id);
}
