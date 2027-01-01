using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>A screen of a window. Its layout and panes say what it shows.</summary>
internal sealed record WorkspaceTab(Guid ViewId);

internal sealed class WorkspaceTabs
{
    private readonly List<WorkspaceTab> views = [];
    public IReadOnlyList<WorkspaceTab> Views { get; }

    public WorkspaceTabs() => Views = views.AsReadOnly();

    public WorkspaceTab? FindView(Guid? viewId) => views.Find(view => view.ViewId == viewId);

    public void Add(Guid viewId) => views.Add(new(viewId));

    public WorkspaceTab? AdjacentView(Guid? currentViewId, int direction)
    {
        if (views.Count == 0) return null;
        var index = views.FindIndex(view => view.ViewId == currentViewId);
        if (index < 0) return direction > 0 ? views[0] : views[^1];
        var offset = ((long)index + direction) % views.Count;
        return views[(int)((offset + views.Count) % views.Count)];
    }

    /// <summary>Puts a screen tab at another place. False when nothing moved.</summary>
    public bool Move(Guid viewId, int index)
    {
        var from = views.FindIndex(view => view.ViewId == viewId);
        if (from < 0) return false;
        var to = Math.Clamp(index, 0, views.Count - 1);
        if (to == from) return false;
        var view = views[from];
        views.RemoveAt(from);
        views.Insert(to, view);
        return true;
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

        return KnownShells.BuiltIn.Select(shell => shell.Id).FirstOrDefault(plain.Contains);
    }
}
