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
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private Task pending = Task.CompletedTask;
    private Task lastAutomatic = Task.CompletedTask;
    // Changes so far, and how many of them an automatic save has captured.
    private long changes, captured;
    internal bool Busy => !pending.IsCompleted;
    internal bool AutosaveScheduled => timer.IsEnabled;

    internal void ConfigureAutosave(Func<Task> save)
    {
        timer.Tick += async (_, _) => await AutosaveAsync(save);
    }

    internal async Task AutosaveAsync(Func<Task> save)
    {
        timer.Stop();
        if (window.IsClosing) return;
        // While a window of the workspace is disconnected, look again until it can be captured.
        if (Busy || window.Workspace.IsChangingLayout(window) || !window.Workspace.CanCapture(window))
        {
            timer.Start();
            return;
        }
        await save();
    }

    internal void MarkDirty()
    {
        if (window.IsClosing) return;
        changes++;
        timer.Stop();
        timer.Start();
    }

    internal bool StopAutosave()
    {
        // A change stays unsaved until a capture includes it and that write does not fail.
        bool dirty = changes != captured || lastAutomatic.IsFaulted || lastAutomatic.IsCanceled;
        timer.Stop();
        return dirty;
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

    private Guid? Queue(WorkspaceSnapshot? snapshot, IReadOnlyList<IWorkspaceWindow> covered)
    {
        if (snapshot is null) return null;
        pending = window.Workspace.SaveAsync(snapshot);
        if (snapshot.Info.Kind == WorkspaceSnapshotKind.Automatic)
        {
            if (covered.Contains(window)) (lastAutomatic, captured) = (pending, changes);
            // Capture and join on the UI thread, before any window can change again.
            // A second close must await this full capture instead of saving only the
            // remaining windows. A later edit schedules a fresh capture as usual.
            foreach (var member in covered.OfType<IWindowSnapshotParticipant>())
            {
                var writer = member.SnapshotWriter;
                writer.timer.Stop();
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
        using var held = dirty ? PendingFinalSaves.Hold(window) : null;
        try
        {
            if (dirty)
            {
                if (mayWait) await LayoutSettle.WaitAsync(() => workspace.IsChangingLayout(window));
                var snapshot = workspace.CaptureLast(window, atClose, out var captured);
                Queue(snapshot, captured);
            }

            await pending;
            if (remember && await Task.Run(() => WorkspaceStorage.Open().LatestCompatible(workspace.Id) is not null))
                await Task.Run(() => marker.Write(WorkspaceStorage.LastWorkspacePath()));
        }
        finally { await folders; }
    }
}
