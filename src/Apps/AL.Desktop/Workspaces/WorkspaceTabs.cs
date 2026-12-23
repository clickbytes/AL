using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed record WorkspaceTab(Guid ViewId, Guid SessionId, bool IsRestored = false);

internal sealed class WorkspaceTabs
{
    private readonly List<WorkspaceTab> views = [];
    public IReadOnlyList<WorkspaceTab> Views { get; }

    public WorkspaceTabs() => Views = views.AsReadOnly();

    public WorkspaceTab? FindSession(Guid? sessionId) => views.Find(view => view.SessionId == sessionId);

    public WorkspaceTab? FindView(Guid? viewId) => views.Find(view => view.ViewId == viewId);

    public bool RebindSession(Guid viewId, Guid expectedSession, Guid replacementSession)
    {
        var index = views.FindIndex(view => view.ViewId == viewId && view.SessionId == expectedSession && !view.IsRestored);
        if (index < 0 || replacementSession == Guid.Empty || views.Any(view => view.SessionId == replacementSession)) return false;
        views[index] = views[index] with { SessionId = replacementSession };
        return true;
    }

    public void Sync(IReadOnlyList<SessionInfo> available, Guid? active)
    {
        views.RemoveAll(view => !view.IsRestored && !available.Any(session => session.Id == view.SessionId));
        if (active is Guid current && FindSession(current) is null && available.Any(session => session.Id == current))
            views.Add(new(Guid.NewGuid(), current));
    }

    public void AddRestoredView(Guid viewId) => views.Add(new(viewId, Guid.Empty, IsRestored: true));

    public void KeepLayoutWithoutPrimary(Guid viewId)
    {
        var index = views.FindIndex(view => view.ViewId == viewId);
        if (index >= 0) views[index] = new(viewId, Guid.Empty, IsRestored: true);
    }

    public WorkspaceTab? AdjacentView(Guid? currentViewId, int direction)
    {
        if (views.Count == 0) return null;
        var index = views.FindIndex(view => view.ViewId == currentViewId);
        if (index < 0) return direction > 0 ? views[0] : views[^1];
        var offset = ((long)index + direction) % views.Count;
        return views[(int)((offset + views.Count) % views.Count)];
    }

    public WorkspaceTab? RemoveView(Guid viewId)
    {
        var index = views.FindIndex(view => view.ViewId == viewId);
        if (index < 0) return null;
        views.RemoveAt(index);
        return views.Count == 0 ? null : views[Math.Min(index, views.Count - 1)];
    }

    public static string? Preferred(IReadOnlyList<string> shells)
    {
        // Neither a request for the user's startup files nor the user's own executable is ever chosen automatically.
        var plain = shells.Where(shell => !KnownShells.Parse(shell).UserProfile && shell != KnownShells.Custom).ToArray();
        if (plain.Any(shell => KnownShells.Find(shell) is null))
            return plain[0];

        // Previous Windows hosts advertised supported IDs in a different order.
        return KnownShells.BuiltIn.Select(shell => shell.Id).FirstOrDefault(plain.Contains);
    }
}
