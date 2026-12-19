using AL.Workspaces;

namespace AL.Desktop;

internal sealed class ScreenLayoutState
{
    private WorkspaceScreenLayout? root;
    private Guid? maximized;

    public WorkspaceScreenLayout? Root => root;
    public WorkspaceScreenLayout? Visible => maximized is { } id ? new WorkspaceScreenLeaf(id) : root;
    public bool IsMaximized => maximized.HasValue;

    public void Select(Guid active, IEnumerable<Guid> available)
    {
        ArgumentNullException.ThrowIfNull(available);
        var ids = available.Where(id => id != Guid.Empty).Distinct().ToHashSet();
        root = Prune(root, ids);
        if (ids.Count == 0) { root = null; maximized = null; return; }
        if (root is null)
            root = new WorkspaceScreenLeaf(ids.Contains(active) ? active : ids.First());
        if (maximized is { } selected && !ids.Contains(selected)) maximized = null;
        if (maximized is not null && active != Guid.Empty && ids.Contains(active) &&
            WorkspaceScreenLayoutOperations.Leaves(root).Contains(active)) maximized = active;
        else if (active != Guid.Empty && ids.Contains(active) &&
            !WorkspaceScreenLayoutOperations.Leaves(root).Contains(active))
        {
            root = new WorkspaceScreenLeaf(active);
            maximized = null;
        }
    }

    internal Guid SelectAfterRemoval(WorkspaceScreenLayout? previous, Guid adjacent, IEnumerable<Guid> available)
    {
        if (previous is null) return adjacent;
        var ids = available.ToHashSet();
        var remaining = WorkspaceScreenLayoutOperations.Leaves(previous).Where(ids.Contains).ToArray();
        var next = remaining.Length > 0 && !remaining.Contains(adjacent) ? remaining[0] : adjacent;
        SetLayout(previous);
        Select(next, ids);
        return next;
    }

    public bool ShowBeside(Guid active, Guid other, WorkspaceSplitAxis axis, int percent)
    {
        var next = WorkspaceScreenLayoutOperations.ShowBeside(root, active, other, axis, percent);
        if (next is null) return false;
        root = next;
        maximized = null;
        return true;
    }

    public bool ToggleMaximize(Guid active)
    {
        if (root is null || WorkspaceScreenLayoutOperations.Select(root, active) is null) return false;
        maximized = maximized == active ? null : active;
        return true;
    }

    public void SetLayout(WorkspaceScreenLayout tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        var ids = WorkspaceScreenLayoutOperations.Leaves(tree).ToArray();
        if (ids.Length == 0 || ids.Any(id => id == Guid.Empty) || ids.Distinct().Count() != ids.Length || !Valid(tree, 0))
            throw new InvalidDataException("Invalid screen layout.");
        root = tree;
        if (maximized is { } active && !ids.Contains(active)) maximized = null;
    }

    public void Clear() { root = null; maximized = null; }

    public static WorkspaceScreenLayout Map(WorkspaceScreenLayout tree, Func<Guid, Guid> map)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(map);
        return tree switch
        {
            WorkspaceScreenLeaf leaf => new WorkspaceScreenLeaf(map(leaf.ScreenId)),
            WorkspaceScreenSplit split => split with { First = Map(split.First, map), Second = Map(split.Second, map) },
            _ => throw new InvalidDataException("Invalid screen layout node.")
        };
    }

    private static WorkspaceScreenLayout? Prune(WorkspaceScreenLayout? tree, HashSet<Guid> available) => tree switch
    {
        WorkspaceScreenLeaf leaf => available.Contains(leaf.ScreenId) ? leaf : null,
        WorkspaceScreenSplit split => PruneBranch(split, available),
        _ => null
    };

    private static WorkspaceScreenLayout? PruneBranch(WorkspaceScreenSplit split, HashSet<Guid> available)
    {
        var first = Prune(split.First, available);
        var second = Prune(split.Second, available);
        return first is null ? second : second is null ? first : split with { First = first, Second = second };
    }

    private static bool Valid(WorkspaceScreenLayout node, int depth) => depth < 24 && node switch
    {
        WorkspaceScreenLeaf leaf => leaf.ScreenId != Guid.Empty,
        WorkspaceScreenSplit split => Enum.IsDefined(split.Axis) && split.FirstPercent is >= 10 and <= 90 &&
            Valid(split.First, depth + 1) && Valid(split.Second, depth + 1),
        _ => false
    };
}
