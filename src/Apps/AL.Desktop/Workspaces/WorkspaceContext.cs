using AL.Workspaces;

namespace AL.Desktop;

internal interface IWorkspaceWindow
{
    WorkspaceContext Workspace { get; }
    bool IsChangingLayout { get; }
    bool IsClosing { get; }
    // False while CaptureWindow would fail, for example without a connection.
    bool CanCapture => true;
    // False for a window that a saved layout does not include.
    bool HoldsLayout => true;
    // True for an empty window that nothing is about to fill. A restore may close it when it needs the room.
    bool CanBeReplaced => false;
    void CloseReplaced() { }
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
        if (id == Guid.Empty) throw new ArgumentException("A session needs an ID.", nameof(id));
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
        source.IsChangingLayout || OpenWindows.Any(w => w.IsChangingLayout);

    internal WorkspaceSnapshot? Capture(IWorkspaceWindow source, IEnumerable<IWorkspaceWindow> open,
        WorkspaceSnapshotKind kind, string? name) => Capture(source, open, kind, name, out _);

    // The initiating window belongs even during its final save on close.
    internal IReadOnlyList<IWorkspaceWindow> Members(IWorkspaceWindow source) => Members(source, openWindows());

    // A closing window belongs until its final save ends.
    internal IEnumerable<IWorkspaceWindow> OpenWindows => openWindows().Where(IsMember);
    internal int OpenWindowCount => OpenWindows.Count();

    private bool IsMember(IWorkspaceWindow window) =>
        window.Workspace.Id == Id && (!window.IsClosing || PendingFinalSaves.Contains(window));

    internal bool CanCapture(IWorkspaceWindow source) => Members(source).All(w => w.CanCapture);

    private IWorkspaceWindow[] Members(IWorkspaceWindow source, IEnumerable<IWorkspaceWindow> open) =>
        open.Where(w => IsMember(w) && !ReferenceEquals(w, source)).OrderBy(w => w.IsClosing).Prepend(source).ToArray();

    // The last save of a closing window. A window that cannot give its state now, because it is changing,
    // disconnected or closed since the close began, stands with its last complete one. Where such a state
    // repeats what is current, for example a screen that has moved, the current state wins.
    internal WorkspaceSnapshot? CaptureLast(IWorkspaceWindow source, IReadOnlyList<IWorkspaceWindow> atClose,
        out IReadOnlyList<IWorkspaceWindow> captured)
    {
        var current = new List<IWorkspaceWindow>();
        var states = new List<(WorkspaceWindowSnapshot State, long Age)>();
        foreach (var window in Members(source).Union(atClose))
        {
            var closed = !ReferenceEquals(window, source) && window.IsClosing && !PendingFinalSaves.Contains(window);
            if (!closed && !window.IsChangingLayout && window.CanCapture)
            {
                current.Add(window);
                if (KnownWindowStates.Capture(window) is { } state) states.Add((state, long.MaxValue));
            }
            else if (window.HoldsLayout)
            {
                if (KnownWindowStates.Last(window) is { } known) states.Add((known.State, known.Order));
                else if (!closed)
                    throw new InvalidOperationException("A window of this session has no complete layout to save yet.");
            }
        }
        captured = current;
        // Current states claim their IDs first, then the newer of the known ones.
        var taken = new HashSet<Guid>();
        var merged = states.OrderByDescending(item => item.Age)
            .Select(item => LayoutIdentities.Claim(item.State, taken)).OfType<WorkspaceWindowSnapshot>().ToArray();
        return Snapshot(merged, WorkspaceSnapshotKind.Automatic, null);
    }

    private WorkspaceSnapshot? Capture(IWorkspaceWindow source, IEnumerable<IWorkspaceWindow> open,
        WorkspaceSnapshotKind kind, string? name, out IReadOnlyList<IWorkspaceWindow> members)
    {
        if (source.Workspace.Id != Id) throw new InvalidOperationException("The window belongs to a different session.");
        members = Members(source, open);
        if (members.Any(w => w.IsChangingLayout))
            throw new InvalidOperationException("Wait for the session layout to finish changing.");
        return Snapshot(members.Select(KnownWindowStates.Capture).OfType<WorkspaceWindowSnapshot>(), kind, name);
    }

    private WorkspaceSnapshot? Snapshot(IEnumerable<WorkspaceWindowSnapshot> states, WorkspaceSnapshotKind kind, string? name)
    {
        var taken = new HashSet<Guid>();
        var windows = states.Select(window => LayoutIdentities.Claim(window, taken)).OfType<WorkspaceWindowSnapshot>()
            .Select(window => window with { MarkerId = SessionMarkerId }).ToArray();
        if (windows.Length == 0) return null;
        // A window without screens counts only when the session has no screen at all.
        windows = windows.Any(window => window.Tabs.Length > 0)
            ? windows.Where(window => window.Tabs.Length > 0).ToArray() : windows[..1];
        // The store rejects a larger layout, and an automatic save would report nothing.
        if (windows.Length > WorkspaceSnapshot.MaximumWindows)
            throw new InvalidOperationException(WorkspaceWindowLimit.Message);
        return new WorkspaceSnapshot(new WorkspaceSnapshotInfo(Guid.NewGuid(), Id, DateTimeOffset.UtcNow, name,
            kind, WorkspaceSnapshot.CurrentSchemaVersion), windows);
    }

    internal void FlushCheckpoint() => Saves.Flush(Id);

    public Task SaveAsync(WorkspaceSnapshot snapshot, bool checkpoint = false)
    {
        if (snapshot.Info.WorkspaceId != Id) throw new InvalidOperationException("The layout belongs to a different session.");
        if (checkpoint && snapshot.Info.Kind != WorkspaceSnapshotKind.Automatic)
            throw new InvalidOperationException("Only automatic layout saves may be combined.");
        var initialName = DisplayName;
        return Saves.Enqueue(Id, () =>
        {
            var store = WorkspaceStorage.Open();
            if (snapshot.Info.Kind == WorkspaceSnapshotKind.Automatic) store.SaveAutomatic(snapshot, keep: 10, initialName: initialName);
            else store.Save(snapshot, initialName);
        }, checkpoint);
    }
}
