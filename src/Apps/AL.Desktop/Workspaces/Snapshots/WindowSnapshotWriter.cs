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
    internal bool Busy => !pending.IsCompleted;

    internal void ConfigureAutosave(Func<Task> save)
    {
        timer.Tick += async (_, _) =>
        {
            timer.Stop();
            if (window.IsClosing) return;
            if (Busy || window.Workspace.IsChangingLayout(window))
            {
                timer.Start();
                return;
            }
            await save();
        };
    }

    internal void MarkDirty()
    {
        if (window.IsClosing) return;
        timer.Stop();
        timer.Start();
    }

    internal bool StopAutosave()
    {
        // Do not discard the final attempt after an earlier failed automatic save.
        bool dirty = timer.IsEnabled || lastAutomatic.IsFaulted || lastAutomatic.IsCanceled;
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
        var workspace = window.Workspace;
        var snapshot = workspace.Capture(window, kind, name, out var members);
        if (snapshot is null) return null;
        pending = workspace.SaveAsync(snapshot);
        if (kind == WorkspaceSnapshotKind.Automatic)
        {
            // Capture and join on the UI thread, before any window can change again.
            // A second close must await this full capture instead of saving only the
            // remaining windows. A later edit schedules a fresh capture as usual.
            foreach (var member in members.OfType<IWindowSnapshotParticipant>())
            {
                var writer = member.SnapshotWriter;
                writer.timer.Stop();
                writer.lastAutomatic = writer.pending = pending;
            }
        }
        return snapshot.Info.Id;
    }

    internal async Task FlushAsync(bool dirty, bool remember)
    {
        // Capture synchronously before the window disposes any of its panes.
        var workspace = window.Workspace;
        var folders = saveFolders();
        try
        {
            if (dirty && !window.IsChangingLayout) QueueSnapshot(WorkspaceSnapshotKind.Automatic, null);

            // Use the time of the selection, independent of how long SQLite takes.
            var marker = new LastWorkspaceMarker(workspace.Id, DateTimeOffset.UtcNow);
            await pending;
            if (remember && await Task.Run(() => WorkspaceStorage.Open().LatestCompatible(workspace.Id) is not null))
                await Task.Run(() => marker.Write(WorkspaceStorage.LastWorkspacePath()));
        }
        finally { await folders; }
    }
}
