using AL.Workspaces;
using Avalonia.Threading;

namespace AL.Desktop;

internal interface IWindowSnapshotParticipant
{
    WindowSnapshotWriter SnapshotWriter { get; }
}

// One window owns its pending work. WorkspaceContext orders writes across all
// windows of the same workspace, even when they have separate context objects.
internal sealed class WindowSnapshotWriter(IWorkspaceWindow window, Func<Task> saveFolders)
{
    private readonly DispatcherTimer retry = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool posted;
    private Action<Exception>? report;
    private Func<Task>? afterSave;
    private Func<bool>? paused;
    private Task pending = Task.CompletedTask;
    private Task? lastAutomatic;
    // Changes so far, and how many of them an automatic save has captured.
    private long changes, captured;
    internal bool AutosaveScheduled => posted || retry.IsEnabled;

    internal void ConfigureAutosave(Action<Exception> failed, Func<Task>? saved = null, Func<bool>? blocked = null)
    {
        report = failed;
        afterSave = saved;
        paused = blocked;
        retry.Tick += async (_, _) => await AutosaveAsync();
    }

    internal async Task AutosaveAsync()
    {
        CancelScheduled();
        if (window.IsClosing) return;
        if (paused?.Invoke() == true || window.Workspace.IsChangingLayout(window) || !window.Workspace.CanCapture(window))
        {
            retry.Start();
            return;
        }
        try
        {
            // Capture on the UI thread after the current edit. The worker can commit
            // this complete layout even if the dispatcher never runs another tick.
            var previous = lastAutomatic;
            var snapshot = window.Workspace.Capture(window, WorkspaceSnapshotKind.Automatic, null, out var members);
            if (Queue(snapshot, members, checkpoint: previous is not null) is null || pending == previous) return;
            var write = pending;
            await write;
            if (window.IsClosing || write != lastAutomatic) return;
            await saveFolders();
            if (!window.IsClosing && afterSave is not null) await afterSave();
        }
        catch (Exception failure)
        {
            if (window.IsClosing) return;
            if (Dirty && !AutosaveScheduled) retry.Start();
            report?.Invoke(failure);
        }
    }

    internal void MarkDirty()
    {
        if (window.IsClosing) return;
        changes++;
        if (posted || report is null) return;
        posted = true;
        Dispatcher.UIThread.Post(async () =>
        {
            if (posted) await AutosaveAsync();
        }, DispatcherPriority.Loaded);
    }

    private bool Dirty => changes != captured || lastAutomatic is { IsFaulted: true } or { IsCanceled: true };

    private void CancelScheduled()
    {
        posted = false;
        retry.Stop();
    }

    internal bool StopAutosave()
    {
        // A change stays unsaved until a capture includes it and that write does not fail.
        CancelScheduled();
        return Dirty;
    }

    internal async Task<Guid?> SaveAsync(WorkspaceSnapshotKind kind, string? name)
    {
        var id = QueueSnapshot(kind, name);
        if (id is null) return null;
        await Task.WhenAll(pending, saveFolders());
        return id;
    }

    private Guid? QueueSnapshot(WorkspaceSnapshotKind kind, string? name)
    {
        var snapshot = window.Workspace.Capture(window, kind, name, out var members);
        return Queue(snapshot, members);
    }

    private Guid? Queue(WorkspaceSnapshot? snapshot, IReadOnlyList<IWorkspaceWindow> covered, bool checkpoint = false)
    {
        if (snapshot is null) return null;
        pending = window.Workspace.SaveAsync(snapshot, checkpoint);
        if (snapshot.Info.Kind == WorkspaceSnapshotKind.Automatic)
        {
            if (covered.Contains(window)) (lastAutomatic, captured) = (pending, changes);
            // Capture and join on the UI thread, before any window can change again.
            // A second close must await this full capture instead of saving only the
            // remaining windows. A later edit schedules a fresh capture as usual.
            foreach (var member in covered.OfType<IWindowSnapshotParticipant>())
            {
                var writer = member.SnapshotWriter;
                writer.CancelScheduled();
                writer.captured = writer.changes;
                writer.lastAutomatic = writer.pending = pending;
            }
        }
        return snapshot.Info.Id;
    }

    // The window disposes its panes only after this task. Without a layout change to wait for,
    // the capture happens before the first await, so windows that close together stay in one layout.
    internal async Task FlushAsync(bool dirty, bool remember, bool mayWait = true)
    {
        var workspace = window.Workspace;
        var atClose = workspace.Members(window);
        // Use the time of the selection, independent of how long the save takes.
        var marker = new LastWorkspaceMarker(workspace.Id, DateTimeOffset.UtcNow);
        var folders = saveFolders();
        // Even a clean close can move a terminal from an open window to a saved
        // session. Invalidate the background count after its last write settles.
        using var held = dirty || lastAutomatic is not null ? PendingFinalSaves.Hold(window) : null;
        try
        {
            if (dirty)
            {
                if (mayWait) await LayoutSettle.WaitAsync(() => workspace.IsChangingLayout(window));
                var snapshot = workspace.CaptureLast(window, atClose, out var captured);
                Queue(snapshot, captured);
            }

            workspace.FlushCheckpoint();
            await pending;
            if (remember && await Task.Run(() => WorkspaceStorage.Open().Latest(workspace.Id) is not null))
                await Task.Run(() => marker.Write(WorkspaceStorage.LastWorkspacePath()));
        }
        finally { await folders; }
    }
}
