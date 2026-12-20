using AL.Workspaces;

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

    private readonly Func<IEnumerable<IWorkspaceWindow>> openWindows;

    internal WorkspaceContext(Guid id) : this(id, WorkspaceWindowRegistry.OpenWindows) { }

    internal WorkspaceContext(Guid id, Func<IEnumerable<IWorkspaceWindow>> openWindows)
    {
        this.openWindows = openWindows ?? throw new ArgumentNullException(nameof(openWindows));
        if (id == Guid.Empty) throw new ArgumentException("A workspace needs an ID.", nameof(id));
        Id = id;
    }

    public Guid Id { get; }
    internal string? DisplayName { get; set; }
    internal string? SessionMarkerId { get; set; }
    public static WorkspaceContext Create() => new(Guid.NewGuid());

    public WorkspaceSnapshot? Capture(IWorkspaceWindow source, WorkspaceSnapshotKind kind, string? name) =>
        Capture(source, openWindows(), kind, name);

    internal WorkspaceSnapshot? Capture(IWorkspaceWindow source, WorkspaceSnapshotKind kind, string? name,
        out IReadOnlyList<IWorkspaceWindow> members) =>
        Capture(source, openWindows(), kind, name, out members);

    internal bool IsChangingLayout(IWorkspaceWindow source) =>
        source.IsChangingLayout || openWindows().Any(w => w.Workspace.Id == Id && !w.IsClosing && w.IsChangingLayout);

    internal WorkspaceSnapshot? Capture(IWorkspaceWindow source, IEnumerable<IWorkspaceWindow> open,
        WorkspaceSnapshotKind kind, string? name) => Capture(source, open, kind, name, out _);

    private WorkspaceSnapshot? Capture(IWorkspaceWindow source, IEnumerable<IWorkspaceWindow> open,
        WorkspaceSnapshotKind kind, string? name, out IReadOnlyList<IWorkspaceWindow> members)
    {
        if (source.Workspace.Id != Id) throw new InvalidOperationException("The window belongs to a different workspace.");
        // Include the initiating window even during its final save on close.
        members = open.Where(w => w.Workspace.Id == Id && !w.IsClosing && !ReferenceEquals(w, source))
            .Prepend(source).ToArray();
        if (members.Any(w => w.IsChangingLayout))
            throw new InvalidOperationException("Wait for the workspace layout to finish changing.");
        var windows = members.Select(w => w.CaptureWindow()).OfType<WorkspaceWindowSnapshot>()
            .Select(window => window with { MarkerId = SessionMarkerId }).ToArray();
        if (windows.Length == 0) return null;
        return new WorkspaceSnapshot(new WorkspaceSnapshotInfo(Guid.NewGuid(), Id, DateTimeOffset.UtcNow, name,
            kind, WorkspaceSnapshot.CurrentSchemaVersion), windows);
    }

    public Task SaveAsync(WorkspaceSnapshot snapshot)
    {
        if (snapshot.Info.WorkspaceId != Id) throw new InvalidOperationException("The layout belongs to a different workspace.");
        var initialName = DisplayName;
        return Saves.Enqueue(Id, () =>
        {
            var store = WorkspaceStorage.Open();
            if (snapshot.Info.Kind == WorkspaceSnapshotKind.Automatic) store.SaveAutomatic(snapshot, keep: 10, initialName: initialName);
            else store.Save(snapshot, initialName);
        });
    }
}
