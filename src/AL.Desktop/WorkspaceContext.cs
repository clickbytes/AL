using AL.Workspaces;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

internal interface IWorkspaceWindow
{
    WorkspaceContext Workspace { get; }
    bool IsChangingLayout { get; }
    bool IsClosing { get; }
    WorkspaceWindowSnapshot? CaptureWindow();
}

// The context belongs to a full user workspace. Host session IDs only identify terminals.
internal sealed class WorkspaceContext
{
    private static readonly WorkspaceSaveQueue Saves = new();

    internal WorkspaceContext(Guid id)
    {
        if (id == Guid.Empty) throw new ArgumentException("A workspace needs an ID.", nameof(id));
        Id = id;
    }

    public Guid Id { get; }
    internal string? DisplayName { get; set; }
    public static WorkspaceContext Create() => new(Guid.NewGuid());

    public WorkspaceSnapshot? Capture(IWorkspaceWindow source, WorkspaceSnapshotKind kind, string? name)
    {
        var open = Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime
            ? lifetime.Windows.OfType<IWorkspaceWindow>() : [];
        return Capture(source, open, kind, name);
    }

    internal WorkspaceSnapshot? Capture(IWorkspaceWindow source, IEnumerable<IWorkspaceWindow> open,
        WorkspaceSnapshotKind kind, string? name)
    {
        if (source.Workspace.Id != Id) throw new InvalidOperationException("The window belongs to a different workspace.");
        // Include the initiating window even during its final save on close.
        var members = open.Where(w => w.Workspace.Id == Id && !w.IsClosing && !ReferenceEquals(w, source))
            .Prepend(source).ToArray();
        if (members.Any(w => w.IsChangingLayout))
            throw new InvalidOperationException("Wait for the workspace layout to finish changing.");
        var windows = members.Select(w => w.CaptureWindow()).OfType<WorkspaceWindowSnapshot>().ToArray();
        if (windows.Length == 0) return null;
        return new WorkspaceSnapshot(new WorkspaceSnapshotInfo(Guid.NewGuid(), Id, DateTimeOffset.UtcNow, name,
            kind, WorkspaceSnapshot.CurrentSchemaVersion), windows);
    }

    public Task SaveAsync(WorkspaceSnapshot snapshot)
    {
        if (snapshot.Info.WorkspaceId != Id) throw new InvalidOperationException("The layout belongs to a different workspace.");
        var store = WorkspaceStorage.Open();
        var initialName = DisplayName;
        return Saves.Enqueue(Id, () =>
        {
            if (snapshot.Info.Kind == WorkspaceSnapshotKind.Automatic) store.SaveAutomatic(snapshot, keep: 10, initialName: initialName);
            else store.Save(snapshot, initialName);
        });
    }
}
