using AL.Workspaces;

/// <summary>One saved session and the owner it was saved from, as the checks of the model and the store read it.</summary>
internal sealed class SnapshotFixture
{
    internal readonly Guid Owner;
    internal readonly Guid Session;
    internal readonly Guid ConnectionId;
    internal readonly WorkspacePaneSnapshot First;
    internal readonly WorkspacePaneSnapshot Second;
    internal readonly WorkspaceSplitSnapshot Branch;
    internal readonly WorkspacePaneSnapshot RepeatedLinkPane;
    internal readonly WorkspaceSplitSnapshot OrderedTree;
    internal readonly WorkspaceTabSnapshot Tab;
    internal readonly WorkspaceDockSnapshot Dock;
    /// <summary>A dock with tools that this build does not know.</summary>
    internal readonly WorkspaceDockSnapshot Foreign;
    internal readonly WorkspaceWindowSnapshot Window;
    internal readonly WorkspaceSnapshot Snapshot;
    internal readonly HashSet<string> Profiles;
    internal readonly HashSet<string> Themes;
    internal readonly WorkspaceOwnerInventory Live;
    internal readonly WorkspaceSnapshot Following;

    internal SnapshotFixture()
    {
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
        var tab = new WorkspaceTabSnapshot(Guid.NewGuid(), second.Id, branch, MarkerId: "tests");
        var dock = new WorkspaceDockSnapshot(345, true, false, 62, new("assistant", ["assistant", "details"]),
            new("files", ["problems", "watch", "files", "sessions"]), LowerActive: true);
        var window = new WorkspaceWindowSnapshot(Guid.NewGuid(), WorkspaceWindowMode.Maximized, "Midnight", tab.Id, [tab], MarkerId: "package", Dock: dock);
        var snapshot = new WorkspaceSnapshot(new(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, "Review", WorkspaceSnapshotKind.Named, WorkspaceSnapshot.CurrentSchemaVersion), [window]);

        var profiles = new HashSet<string>(StringComparer.Ordinal) { "cmd" };
        var themes = new HashSet<string>(StringComparer.Ordinal) { "Midnight" };
        var live = new WorkspaceOwnerInventory(owner, new HashSet<Guid> { session }, new HashSet<Guid>());
        // A window that follows the settings has no theme of its own: it is saved without one and restored without one.
        var following = snapshot with { Info = snapshot.Info with { Id = Guid.NewGuid(), WorkspaceId = Guid.NewGuid() }, Windows = [window with { ThemeId = null }] };
        Owner = owner;
        Session = session;
        ConnectionId = connectionId;
        First = first;
        Second = second;
        Branch = branch;
        RepeatedLinkPane = repeatedLinkPane;
        OrderedTree = orderedTree;
        Tab = tab;
        Dock = dock;
        Foreign = dock with { Upper = new("git.history", ["git.history", new string('z', 32)]), Lower = null, LowerActive = false };
        Window = window;
        Snapshot = snapshot;
        Profiles = profiles;
        Themes = themes;
        Live = live;
        Following = following;
    }

    internal static void Check(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
    }

    internal static void Reject<T>(Action action, string reason) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException(reason);
    }
}
