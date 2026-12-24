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
        var saves = 0;
        Task Save() { saves++; return Task.CompletedTask; }
        a.Disconnected = true;
        await writer.AutosaveAsync(Save);
        Check(saves == 0 && writer.AutosaveScheduled, "a disconnected window did not keep its automatic save waiting");
        a.Disconnected = false;
        await writer.AutosaveAsync(Save);
        Check(saves == 1, "the automatic save did not run after the reconnect");
        Check(writer.StopAutosave(), "a later change did not mark the window again");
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

    private static WorkspaceSnapshot? Latest(Member member) => WorkspaceStorage.Open().LatestCompatible(member.Workspace.Id);

    private static int Stored(Member member) => Latest(member)?.Windows.Length ?? 0;

    private static WorkspaceWindowMode? Mode(Member workspace, Member window) =>
        Latest(workspace)?.Windows.FirstOrDefault(item => item.Id == window.Id)?.Mode;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private sealed class Member(WorkspaceContext workspace) : IWorkspaceWindow
    {
        private readonly Guid pane = Guid.NewGuid(), tab = Guid.NewGuid();
        public Guid Id { get; } = Guid.NewGuid();
        public WorkspaceContext Workspace => workspace;
        public bool Changing, Disconnected;
        public WorkspaceWindowMode Mode = WorkspaceWindowMode.Normal;
        public bool IsChangingLayout => Changing;
        public bool IsClosing => false;
        public bool CanCapture => !Disconnected;
        public WorkspaceWindowSnapshot? CaptureWindow()
        {
            if (Disconnected) throw new InvalidOperationException("Reconnect the session host before saving this layout.");
            var leaf = new WorkspacePaneSnapshot(pane, "cmd");
            return new(Id, Mode, "Carbon", tab, [new WorkspaceTabSnapshot(tab, pane, leaf)]);
        }
    }
}
