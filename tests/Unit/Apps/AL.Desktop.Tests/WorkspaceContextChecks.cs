using AL.Desktop;
using AL.Workspaces;

internal static class WorkspaceContextChecks
{
    internal static async Task RunAsync()
    {
        var a = WorkspaceContext.Create();
        var b = WorkspaceContext.Create();
        var primary = new Member(a);
        var secondary = new Member(new WorkspaceContext(a.Id));
        var unrelated = new Member(b) { Busy = true };
        var closed = new Member(a) { Closed = true };
        var windows = new[] { primary, unrelated, secondary, closed };

        WorkspaceSnapshot? Capture() => a.Capture(primary, windows, WorkspaceSnapshotKind.Named, "A");
        var first = Capture();
        Check(first is not null && first.Info.WorkspaceId == a.Id && first.Windows.Length == 2 &&
            first.Windows.Select(w => w.Id).ToHashSet().SetEquals([primary.Id, secondary.Id]) &&
            unrelated.Captures == 0 && closed.Captures == 0, "filter windows before capturing");
        secondary.Busy = true;
        Reject(() => Capture(), "a partial workspace cannot replace the last layout");
        secondary.Busy = false;
        Reject(() => b.Capture(primary, windows, WorkspaceSnapshotKind.Named, "B"), "foreign source");
        Reject(() => b.SaveAsync(first!), "cross-workspace write");
        primary.Empty = true;
        secondary.Closed = true;
        Check(Capture() is null, "skip empty captures");
        primary.Empty = false;
        primary.Closed = true;
        Check(Capture()?.Windows.Length == 1, "last save on close");
        CheckWindowLimit();
        await CheckQueueAsync(a.Id, b.Id);
        Console.WriteLine("PASS workspace A/B isolation, closed and busy windows, scoped FIFO, failed write recovery");
    }

    private static void CheckWindowLimit()
    {
        var context = WorkspaceContext.Create();
        var windows = Enumerable.Range(0, 9).Select(_ => new Member(context)).ToArray();
        var eight = context.Capture(windows[0], windows.Take(8), WorkspaceSnapshotKind.Named, "eight");
        var directory = Directory.CreateTempSubdirectory("al-window-limit-");
        try
        {
            new WorkspaceSnapshotStore(Path.Combine(directory.FullName, "workspace.db")).Save(eight!);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            directory.Delete(recursive: true);
        }
        try
        {
            context.Capture(windows[0], windows, WorkspaceSnapshotKind.Named, "nine");
            throw new Exception("a ninth window passed the capture and would fail in the store without a message");
        }
        catch (InvalidOperationException failure) { Check(failure.Message.Contains("8 windows"), failure.Message); }
        CheckRefusedRestore(eight!);
    }

    // An empty window can receive a screen, so it counts. A restore may replace one.
    private static void CheckRefusedRestore(WorkspaceSnapshot eight)
    {
        var open = new List<IWorkspaceWindow>();
        var context = new WorkspaceContext(eight.Info.WorkspaceId, () => open);
        open.AddRange(Enumerable.Range(0, 7).Select(_ => new Member(context)));
        var empty = new Member(context) { Empty = true };
        open.Add(empty);
        Check(WorkspaceWindowLimit.Refusal(context) is not null, "a ninth window was accepted beside an empty one");
        Check(WorkspaceWindowLimit.Replaceable(context) == empty &&
            WorkspaceWindowLimit.Refusal(context, 1, empty) is null, "a restore could not replace an empty window");
        empty.Starting = true;
        Check(WorkspaceWindowLimit.Replaceable(context) is null && WorkspaceWindowLimit.Refusal(context, 1, empty) is not null,
            "a restore would close a window that starts a terminal");
        open[^1] = new Member(context);
        Check(WorkspaceWindowLimit.Replaceable(context) is null, "a window with screens was offered for replacement");
        var one = eight with { Windows = [eight.Windows[0]] };
        try
        {
            WorkspaceRestoreCoordinator.OpenAsync(context, new WorkspaceRestoreSelection(one, null), [], () => false)
                .GetAwaiter().GetResult();
            throw new Exception("a restore opened a ninth window");
        }
        catch (InvalidOperationException failure) { Check(failure.Message.Contains("8 windows"), failure.Message); }
    }

    private static async Task CheckQueueAsync(Guid a, Guid b)
    {
        var queue = new WorkspaceSaveQueue();
        using var release = new ManualResetEventSlim();
        var timeout = TimeSpan.FromSeconds(10);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sequence = new List<int>();
        var first = queue.Enqueue(a, () =>
        {
            started.SetResult();
            if (!release.Wait(timeout)) throw new TimeoutException();
            sequence.Add(1);
            throw new IOException("injected first write failure");
        });
        await started.Task.WaitAsync(timeout);
        var next = queue.Enqueue(a, () => sequence.Add(2));
        var last = queue.Enqueue(a, () => sequence.Add(3));
        try
        {
            await queue.Enqueue(b, () => { }).WaitAsync(timeout);
            Check(!next.IsCompleted && !last.IsCompleted, "A waits for A while B advances");
        }
        finally { release.Set(); }
        try { await first; throw new InvalidOperationException("Failure should reach original caller."); }
        catch (IOException) { }
        await Task.WhenAll(next, last).WaitAsync(timeout);
        Check(sequence.SequenceEqual([1, 2, 3]), "preserve order after failure");
        var checkpoint = queue.Enqueue(a, () => sequence.Add(-1), checkpoint: true);
        var replacement = queue.Enqueue(a, () => sequence.Add(4), checkpoint: true);
        var named = queue.Enqueue(a, () => sequence.Add(5));
        var later = queue.Enqueue(a, () => sequence.Add(6), checkpoint: true);
        queue.Flush(a);
        await Task.WhenAll(checkpoint, replacement, named, later).WaitAsync(timeout);
        Check(checkpoint == replacement && later != replacement && sequence.SequenceEqual([1, 2, 3, 4, 5, 6]),
            "replacing a checkpoint crossed a named save or wrote an obsolete layout");
    }

    private static void Reject(Action action, string reason)
    {
        try { action(); }
        catch (InvalidOperationException) { return; }
        throw new Exception(reason);
    }

    private static void Check(bool condition, string reason)
    {
        if (!condition) throw new Exception(reason);
    }

    private sealed class Member(WorkspaceContext workspace) : IWorkspaceWindow
    {
        public WorkspaceContext Workspace => workspace;
        public Guid Id { get; } = Guid.NewGuid();
        public bool Busy, Closed, Empty;
        public int Captures;
        public bool IsChangingLayout => Busy;
        public bool IsClosing => Closed;
        public bool HoldsLayout => !Empty;
        public bool Starting;
        public bool CanBeReplaced => Empty && !Starting && !Closed;
        public WorkspaceWindowSnapshot? CaptureWindow()
        {
            Captures++;
            if (Empty) return null;
            var pane = new WorkspacePaneSnapshot(Guid.NewGuid(), "cmd");
            var tab = new WorkspaceTabSnapshot(Guid.NewGuid(), pane.Id, pane);
            return new(Id, WorkspaceWindowMode.Normal, "Carbon", tab.Id, [tab]);
        }
    }
}
