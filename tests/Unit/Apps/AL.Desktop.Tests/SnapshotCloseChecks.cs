using AL.Desktop;
using AL.Workspaces;

// The last save of a closing window while a layout of the workspace is changing, and the mark of unsaved changes.
internal static class SnapshotCloseChecks
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    internal static async Task RunAsync()
    {
        var previousInstance = Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE");
        var instance = Guid.NewGuid();
        var root = Path.Combine(Path.GetTempPath(), "AL-workspace-tests", instance.ToString("N"));
        Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", instance.ToString("D"));
        var passed = false;
        try
        {
            await CheckOtherWindowChangingAsync();
            await CheckOwnChangeAsync();
            await CheckStuckChangeAsync();
            await CheckFailedSaveStaysMarkedAsync();
            await CheckWindowsClosingTogetherAsync();
            await CheckEarlierCloseDisappearsAsync();
            await CheckMovedScreenAsync();
            await CheckMovedPaneAsync();
            passed = true;
            Console.WriteLine("PASS last save waits for layout changes, keeps known state and keeps failed changes marked");
        }
        finally
        {
            Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", previousInstance);
            if (!passed) Console.WriteLine($"Snapshot close files kept in {root}");
            else if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static async Task CheckOtherWindowChangingAsync()
    {
        var (a, b) = Pair();
        a.Mode = WorkspaceWindowMode.Maximized;
        b.Changing = true;
        var flush = new WindowSnapshotWriter(a, NoFolders).FlushAsync(true, false);
        Check(!flush.IsCompleted, "the last save did not wait for the other window");
        b.Changing = false;
        await flush.WaitAsync(Limit);
        Check(Stored(a) == 2 && Mode(a, a) == WorkspaceWindowMode.Maximized,
            "closing A while B changes its layout lost the last change of A");
    }

    private static async Task CheckOwnChangeAsync()
    {
        var (a, _) = Pair();
        a.Mode = WorkspaceWindowMode.FullScreen;
        a.Changing = true;
        var flush = new WindowSnapshotWriter(a, NoFolders).FlushAsync(true, false);
        a.Changing = false;
        await flush.WaitAsync(Limit);
        Check(Mode(a, a) == WorkspaceWindowMode.FullScreen, "a window that was changing its own layout lost its last change");
    }

    private static async Task CheckStuckChangeAsync()
    {
        var (a, b) = Pair();
        // Both windows have a complete state from an earlier save.
        await new WindowSnapshotWriter(a, NoFolders).SaveAsync(WorkspaceSnapshotKind.Automatic, null).WaitAsync(Limit);
        a.Mode = WorkspaceWindowMode.Maximized;
        b.Changing = true;
        b.Mode = WorkspaceWindowMode.FullScreen;
        await new WindowSnapshotWriter(a, NoFolders).FlushAsync(true, false).WaitAsync(Limit);
        Check(Mode(a, a) == WorkspaceWindowMode.Maximized, "a change that does not end dropped the last change of A");
        Check(Stored(a) == 2 && Mode(a, b) == WorkspaceWindowMode.Normal, "a half-changed layout was stored");
    }

    private static async Task CheckFailedSaveStaysMarkedAsync()
    {
        var (a, _) = Pair();
        var writer = new WindowSnapshotWriter(a, NoFolders);
        writer.MarkDirty();
        writer.StopAutosave(); // The timer stops before it saves.
        a.Disconnected = true;
        try
        {
            await writer.SaveAsync(WorkspaceSnapshotKind.Automatic, null);
            throw new Exception("The injected capture failure was not observed.");
        }
        catch (InvalidOperationException) { }
        Check(writer.StopAutosave(), "a save that failed while it captured was forgotten");
        a.Disconnected = false;
        await writer.SaveAsync(WorkspaceSnapshotKind.Automatic, null).WaitAsync(Limit);
        Check(!writer.StopAutosave(), "a completed save did not clear the mark");
        writer.MarkDirty();
        var previous = Latest(a)!.Info.Id;
        a.Disconnected = true;
        await writer.AutosaveAsync();
        Check(Latest(a)!.Info.Id == previous && writer.AutosaveScheduled, "a disconnected window did not keep its automatic save waiting");
        a.Disconnected = false;
        await writer.AutosaveAsync().WaitAsync(Limit);
        Check(Latest(a)!.Info.Id != previous && !writer.StopAutosave(), "the automatic save did not run after the reconnect");
        writer.MarkDirty();
        Check(writer.StopAutosave(), "a later change did not mark the window again");
    }

    // C is changing. All three close, in every order, before the change ends.
    private static async Task CheckWindowsClosingTogetherAsync()
    {
        foreach (var order in new[] { "ABC", "ACB", "BAC", "BCA", "CAB", "CBA", "AB", "BA" })
        {
            var (a, b, c) = Three();
            await new WindowSnapshotWriter(a, NoFolders).SaveAsync(WorkspaceSnapshotKind.Automatic, null).WaitAsync(Limit);
            c.Changing = true;
            var flushes = new List<Task>();
            foreach (var name in order)
            {
                var member = name == 'A' ? a : name == 'B' ? b : c;
                member.Mode = WorkspaceWindowMode.Maximized;
                member.Closing = true;
                flushes.Add(new WindowSnapshotWriter(member, NoFolders).FlushAsync(true, false));
            }
            c.Changing = false;
            await Task.WhenAll(flushes).WaitAsync(Limit);
            Check(Stored(a) == 3, $"closing {order} during a layout change left {Stored(a)} of 3 windows");
        }
    }

    private static async Task CheckEarlierCloseDisappearsAsync()
    {
        var (a, b, c) = Three();
        b.Closing = true;
        await new WindowSnapshotWriter(b, NoFolders).FlushAsync(true, false).WaitAsync(Limit);
        await new WindowSnapshotWriter(a, NoFolders).SaveAsync(WorkspaceSnapshotKind.Automatic, null).WaitAsync(Limit);
        Check(Stored(a) == 2 && Mode(a, b) is null && Mode(a, c) is not null,
            "a window whose final save had finished stayed in a later layout");
    }

    // S2 moves from A to B after both were captured. A is then changing for long, and B closes.
    private static async Task CheckMovedScreenAsync()
    {
        var (a, b) = Pair();
        var moved = Screen(Leaf());
        a.Tabs.Add(moved);
        await new WindowSnapshotWriter(a, NoFolders).SaveAsync(WorkspaceSnapshotKind.Automatic, null).WaitAsync(Limit);
        a.Tabs.Remove(moved);
        b.Tabs.Add(moved);
        a.Changing = true;
        b.Closing = true;
        await new WindowSnapshotWriter(b, NoFolders).FlushAsync(true, false).WaitAsync(Limit);
        var stored = Latest(a)!;
        Check(stored.Windows.Single(w => w.Id == a.Id).Tabs.Single().Id != moved.Id &&
            stored.Windows.Single(w => w.Id == b.Id).Tabs.Any(tab => tab.Id == moved.Id), "a moved screen was not stored once");
    }

    private static async Task CheckMovedPaneAsync()
    {
        var (a, b) = Pair();
        var stays = Leaf();
        var moves = Leaf();
        var split = new WorkspaceSplitSnapshot(Guid.NewGuid(), WorkspaceSplitAxis.Horizontal, 50, stays, moves);
        a.Tabs[0] = new(a.Tabs[0].Id, moves.Id, split);
        await new WindowSnapshotWriter(a, NoFolders).SaveAsync(WorkspaceSnapshotKind.Automatic, null).WaitAsync(Limit);
        a.Tabs[0] = new(a.Tabs[0].Id, stays.Id, stays);
        b.Tabs.Add(Screen(moves));
        a.Changing = true;
        b.Closing = true;
        await new WindowSnapshotWriter(b, NoFolders).FlushAsync(true, false).WaitAsync(Limit);
        var tab = Latest(a)!.Windows.Single(w => w.Id == a.Id).Tabs.Single();
        Check(tab.Root == stays && tab.ActivePaneId == stays.Id, "a moved pane was not stored once");
    }

    private static WorkspacePaneSnapshot Leaf() => new(Guid.NewGuid(), "cmd");

    private static WorkspaceTabSnapshot Screen(WorkspacePaneSnapshot pane) => new(Guid.NewGuid(), pane.Id, pane);

    private static (Member A, Member B, Member C) Three()
    {
        var id = Guid.NewGuid();
        var open = new List<IWorkspaceWindow>();
        Member Add()
        {
            var member = new Member(new WorkspaceContext(id, () => open));
            open.Add(member);
            return member;
        }
        return (Add(), Add(), Add());
    }

    private static Task NoFolders() => Task.CompletedTask;

    private static (Member A, Member B) Pair()
    {
        var id = Guid.NewGuid();
        var open = new List<IWorkspaceWindow>();
        var a = new Member(new WorkspaceContext(id, () => open));
        var b = new Member(new WorkspaceContext(id, () => open));
        open.Add(a);
        open.Add(b);
        return (a, b);
    }

    private static WorkspaceSnapshot? Latest(Member member) => WorkspaceStorage.Open().Latest(member.Workspace.Id);

    private static int Stored(Member member) => Latest(member)?.Windows.Length ?? 0;

    private static WorkspaceWindowMode? Mode(Member workspace, Member window) =>
        Latest(workspace)?.Windows.FirstOrDefault(item => item.Id == window.Id)?.Mode;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private sealed class Member(WorkspaceContext workspace) : IWorkspaceWindow
    {
        public List<WorkspaceTabSnapshot> Tabs { get; } = [Screen(Leaf())];
        public bool Closing;
        public Guid Id { get; } = Guid.NewGuid();
        public WorkspaceContext Workspace => workspace;
        public bool Changing, Disconnected;
        public WorkspaceWindowMode Mode = WorkspaceWindowMode.Normal;
        public bool IsChangingLayout => Changing;
        public bool IsClosing => Closing;
        public bool CanCapture => !Disconnected;
        public WorkspaceWindowSnapshot? CaptureWindow()
        {
            if (Disconnected) throw new InvalidOperationException("Reconnect the session host before saving this layout.");
            var visible = Tabs.Count < 2 ? null : new WorkspaceScreenSplit(WorkspaceSplitAxis.Horizontal, 50,
                new WorkspaceScreenLeaf(Tabs[0].Id), new WorkspaceScreenLeaf(Tabs[^1].Id));
            return new(Id, Mode, "Carbon", Tabs[^1].Id, [.. Tabs], visible);
        }
    }
}
