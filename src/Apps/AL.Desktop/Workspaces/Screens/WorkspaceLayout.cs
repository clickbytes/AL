using System.Diagnostics.CodeAnalysis;

namespace AL.Desktop;

// First is left for Horizontal and above for Vertical.
internal enum WorkspaceAxis { Horizontal, Vertical }

internal abstract record WorkspaceNode
{
    public abstract Guid Id { get; }
}
internal sealed record WorkspacePane(Guid PaneId, Guid? SessionId) : WorkspaceNode
{
    public override Guid Id => PaneId;
}
internal sealed record WorkspaceSplit(Guid SplitId, WorkspaceAxis Axis, int FirstPercent,
    WorkspaceNode First, WorkspaceNode Second) : WorkspaceNode
{
    public override Guid Id => SplitId;
}

internal sealed class WorkspaceLayout
{
    public const int MaximumPanes = 4;
    public const int MinimumRatio = 10;
    public const int MaximumRatio = 90;
    /// <summary>How far one press of a resize shortcut moves a divider, in percent.</summary>
    public const int ResizeStep = 5;

    private WorkspaceLayout(WorkspaceNode root, Guid activePaneId)
    {
        Root = root;
        ActivePaneId = activePaneId;
        Panes = Array.AsReadOnly(Leaves(root).ToArray());
    }

    public WorkspaceNode Root { get; }
    public Guid ActivePaneId { get; }
    public IReadOnlyList<WorkspacePane> Panes { get; }

    public static bool TryRestore(WorkspaceNode? root, Guid activePaneId, [NotNullWhen(true)] out WorkspaceLayout? layout)
    {
        layout = null;
        var ids = new HashSet<Guid>();
        var count = 0;
        if (root is null || !Validate(root, 0, ids, ref count) || !Leaves(root).Any(pane => pane.PaneId == activePaneId))
            return false;
        layout = new WorkspaceLayout(root, activePaneId);
        return true;
    }

    public bool TrySplit(Guid paneId, WorkspacePane? added, Guid splitId, WorkspaceAxis axis, int firstPercent,
        out WorkspaceLayout next)
    {
        next = this;
        if (Panes.Count == MaximumPanes || FindPane(paneId) is not { } target || added is null ||
            added.PaneId == Guid.Empty || added.SessionId == Guid.Empty || FindNode(Root, added.PaneId) is not null ||
            splitId == added.PaneId || !CanInsertSplit(splitId, axis, firstPercent))
            return false;
        var split = new WorkspaceSplit(splitId, axis, firstPercent, target, added);
        next = new WorkspaceLayout(Rewrite(Root, node => node.Id == paneId ? split : node)!, added.PaneId);
        return true;
    }

    public bool TryClose(Guid paneId, out WorkspaceLayout next)
    {
        next = this;
        if (Panes.Count == 1 || FindPane(paneId) is null) return false;
        var root = Rewrite(Root, node => node.Id == paneId ? null : node)!;
        var active = ActivePaneId == paneId ? Sibling(Root, paneId)!.PaneId : ActivePaneId;
        next = new WorkspaceLayout(root, active);
        return true;
    }

    public bool TryMove(Guid paneId, Guid targetId, Guid splitId, WorkspaceAxis axis, int firstPercent, bool placeFirst,
        out WorkspaceLayout next)
    {
        next = this;
        if (paneId == targetId || FindPane(paneId) is not { } source || FindPane(targetId) is not { } target ||
            !CanInsertSplit(splitId, axis, firstPercent))
            return false;
        var remaining = Rewrite(Root, node => node.Id == paneId ? null : node)!;
        var split = new WorkspaceSplit(splitId, axis, firstPercent, placeFirst ? source : target, placeFirst ? target : source);
        next = new WorkspaceLayout(Rewrite(remaining, node => node.Id == targetId ? split : node)!, ActivePaneId);
        return true;
    }

    public bool TrySwap(Guid firstId, Guid secondId, out WorkspaceLayout next)
    {
        next = this;
        if (firstId == secondId || FindPane(firstId) is not { } first || FindPane(secondId) is not { } second)
            return false;
        var root = Rewrite(Root, node => node.Id == firstId ? second : node.Id == secondId ? first : node)!;
        next = new WorkspaceLayout(root, ActivePaneId);
        return true;
    }

    public bool TryResize(Guid splitId, int firstPercent, out WorkspaceLayout next)
    {
        next = this;
        if (FindNode(Root, splitId) is not WorkspaceSplit split || !ValidRatio(firstPercent)) return false;
        if (split.FirstPercent == firstPercent) return true;
        var root = Rewrite(Root, node => node.Id == splitId ? ((WorkspaceSplit)node) with { FirstPercent = firstPercent } : node)!;
        next = new WorkspaceLayout(root, ActivePaneId);
        return true;
    }

    /// <summary>Moves the nearest divider of that direction around the pane. False without such a divider.</summary>
    public bool TryResizeToward(Guid paneId, PaneDirection direction, int step, out WorkspaceLayout next)
    {
        next = this;
        var axis = direction is PaneDirection.Left or PaneDirection.Right
            ? WorkspaceAxis.Horizontal : WorkspaceAxis.Vertical;
        if (NearestSplit(Root, paneId, axis) is not { } split) return false;
        var change = direction is PaneDirection.Right or PaneDirection.Down ? step : -step;
        return TryResize(split.SplitId, Math.Clamp(split.FirstPercent + change, MinimumRatio, MaximumRatio), out next);
    }

    private static WorkspaceSplit? NearestSplit(WorkspaceNode node, Guid paneId, WorkspaceAxis axis)
    {
        if (node is not WorkspaceSplit split) return null;
        var holder = FindNode(split.First, paneId) is not null ? split.First
            : FindNode(split.Second, paneId) is not null ? split.Second : null;
        return holder is null ? null : NearestSplit(holder, paneId, axis) ?? (split.Axis == axis ? split : null);
    }

    public bool TryActivate(Guid paneId, out WorkspaceLayout next)
    {
        next = this;
        if (FindPane(paneId) is null) return false;
        if (paneId != ActivePaneId) next = new WorkspaceLayout(Root, paneId);
        return true;
    }

    public bool TryBind(Guid paneId, Guid sessionId, out WorkspaceLayout next)
    {
        next = this;
        if (sessionId == Guid.Empty || FindPane(paneId) is not { SessionId: null } pane) return false;
        var bound = pane with { SessionId = sessionId };
        var root = Rewrite(Root, node => node.Id == paneId ? bound : node)!;
        next = new WorkspaceLayout(root, ActivePaneId);
        return true;
    }

    internal bool TryUnbind(Guid paneId, Guid expectedSession, out WorkspaceLayout next)
    {
        next = this;
        if (FindPane(paneId) is not { } pane || pane.SessionId != expectedSession) return false;
        var empty = pane with { SessionId = null };
        next = new WorkspaceLayout(Rewrite(Root, node => node.Id == paneId ? empty : node)!, ActivePaneId);
        return true;
    }

    public WorkspacePane? DirectionalNeighbor(Guid paneId, PaneDirection direction) =>
        PaneGeometry.FindNeighbor(Root, paneId, direction);

    public bool TryEqualize(out WorkspaceLayout next)
    {
        var root = Equalize(Root, out var changed);
        next = changed ? new WorkspaceLayout(root, ActivePaneId) : this;
        return changed;
    }

    private static WorkspaceNode Equalize(WorkspaceNode node, out bool changed)
    {
        if (node is not WorkspaceSplit split) { changed = false; return node; }
        var first = Equalize(split.First, out var firstChanged);
        var second = Equalize(split.Second, out var secondChanged);
        changed = firstChanged || secondChanged || split.FirstPercent != 50;
        return split with { FirstPercent = 50, First = first, Second = second };
    }

    private static WorkspacePane? Sibling(WorkspaceNode node, Guid paneId)
    {
        if (node is not WorkspaceSplit split) return null;
        if (split.First.Id == paneId) return Leaves(split.Second).First();
        if (split.Second.Id == paneId) return Leaves(split.First).First();
        return Sibling(split.First, paneId) ?? Sibling(split.Second, paneId);
    }

    private WorkspacePane? FindPane(Guid id) => Panes.FirstOrDefault(pane => pane.PaneId == id);

    private bool CanInsertSplit(Guid id, WorkspaceAxis axis, int ratio) =>
        id != Guid.Empty && FindNode(Root, id) is null && ValidAxis(axis) && ValidRatio(ratio);

    private static bool ValidAxis(WorkspaceAxis axis) => axis is WorkspaceAxis.Horizontal or WorkspaceAxis.Vertical;
    private static bool ValidRatio(int ratio) => ratio is >= MinimumRatio and <= MaximumRatio;

    private static bool Validate(WorkspaceNode? node, int depth, HashSet<Guid> ids, ref int count)
    {
        if (node is null || depth >= MaximumPanes || node.Id == Guid.Empty || !ids.Add(node.Id)) return false;
        return node switch
        {
            WorkspacePane pane => pane.SessionId != Guid.Empty && ++count <= MaximumPanes,
            WorkspaceSplit split => ValidAxis(split.Axis) && ValidRatio(split.FirstPercent) &&
                Validate(split.First, depth + 1, ids, ref count) && Validate(split.Second, depth + 1, ids, ref count),
            _ => false
        };
    }

    private static IEnumerable<WorkspacePane> Leaves(WorkspaceNode node) => node is WorkspacePane pane
        ? [pane] : Leaves(((WorkspaceSplit)node).First).Concat(Leaves(((WorkspaceSplit)node).Second));

    private static WorkspaceNode? FindNode(WorkspaceNode node, Guid id)
    {
        if (node.Id == id) return node;
        return node is WorkspaceSplit split ? FindNode(split.First, id) ?? FindNode(split.Second, id) : null;
    }

    private static WorkspaceNode? Rewrite(WorkspaceNode node, Func<WorkspaceNode, WorkspaceNode?> change)
    {
        if (node is WorkspaceSplit split)
        {
            var first = Rewrite(split.First, change);
            var second = Rewrite(split.Second, change);
            if (first is null || second is null) return first ?? second;
            if (!ReferenceEquals(first, split.First) || !ReferenceEquals(second, split.Second))
                node = split with { First = first, Second = second };
        }
        return change(node);
    }
}

internal enum PaneDirection { Left, Right, Up, Down }

internal static class WorkspaceActionTarget
{
    internal static bool IsCurrent(WorkspaceLayout captured, WorkspaceLayout? current, Guid paneId) =>
        ReferenceEquals(captured, current) && captured.Panes.Any(pane => pane.PaneId == paneId);
}

internal sealed class PaneZoomState
{
    private Guid? viewId;
    private Guid? paneId;

    internal void Toggle(Guid view, Guid pane)
    {
        if (viewId == view && paneId == pane) { Clear(); return; }
        viewId = view;
        paneId = pane;
    }

    internal void ClearForViewChange(Guid? view)
    {
        if (viewId != view) Clear();
    }

    internal bool IsZoomed(Guid view, Guid pane) => viewId == view && paneId == pane;

    internal bool Restore(Guid view)
    {
        if (viewId != view) return false;
        Clear();
        return true;
    }

    internal WorkspaceLayout Display(Guid view, WorkspaceLayout saved)
    {
        if (viewId != view || paneId is not Guid id) return saved;
        var pane = saved.Panes.FirstOrDefault(item => item.PaneId == id);
        if (id == saved.ActivePaneId && pane is not null && WorkspaceLayout.TryRestore(pane, id, out var zoom))
            return zoom;
        Clear();
        return saved;
    }

    private void Clear() { viewId = null; paneId = null; }
}

// Projects the split tree into normalized rectangles, then ranks panes in the requested direction.
internal static class PaneGeometry
{
    internal readonly record struct Rect(double Left, double Top, double Right, double Bottom)
    {
        internal double CenterX => (Left + Right) / 2;
        internal double CenterY => (Top + Bottom) / 2;
    }

    internal static IReadOnlyDictionary<Guid, Rect> Rectangles(WorkspaceNode root)
    {
        var result = new Dictionary<Guid, Rect>();
        Add(root, new Rect(0, 0, 1, 1), result);
        return result;
    }

    internal static WorkspacePane? FindNeighbor(WorkspaceNode root, Guid id, PaneDirection direction)
    {
        var rects = Rectangles(root);
        if (!rects.TryGetValue(id, out var source)) return null;
        var horizontal = direction is PaneDirection.Left or PaneDirection.Right;
        var forward = direction is PaneDirection.Right or PaneDirection.Down;
        return Leaves(root).Select((pane, order) => (pane, order, rect: rects[pane.PaneId]))
            .Where(item => item.pane.PaneId != id && IsCandidate(source, item.rect, horizontal, forward))
            .OrderBy(item => SharedEdge(source, item.rect, horizontal, forward) ? 0 : 1)
            .ThenByDescending(item => Overlap(source, item.rect, horizontal))
            .ThenBy(item => Distance(source, item.rect, horizontal))
            .ThenBy(item => item.order).Select(item => item.pane).FirstOrDefault();
    }

    private static bool IsCandidate(Rect a, Rect b, bool horizontal, bool forward) => horizontal
        ? (forward ? b.Left >= a.Right - 1e-9 : b.Right <= a.Left + 1e-9) && Overlap(a, b, true) >= 0
        : (forward ? b.Top >= a.Bottom - 1e-9 : b.Bottom <= a.Top + 1e-9) && Overlap(a, b, false) >= 0;
    private static bool SharedEdge(Rect a, Rect b, bool h, bool f) => h
        ? Math.Abs((f ? a.Right - b.Left : a.Left - b.Right)) < 1e-9 && Overlap(a,b,true) > 0
        : Math.Abs((f ? a.Bottom - b.Top : a.Top - b.Bottom)) < 1e-9 && Overlap(a,b,false) > 0;
    private static double Overlap(Rect a, Rect b, bool h) => h ? Math.Min(a.Bottom,b.Bottom)-Math.Max(a.Top,b.Top) : Math.Min(a.Right,b.Right)-Math.Max(a.Left,b.Left);
    private static double Distance(Rect a, Rect b, bool h) => h ? Math.Abs(a.CenterX-b.CenterX) : Math.Abs(a.CenterY-b.CenterY);
    private static void Add(WorkspaceNode node, Rect rect, Dictionary<Guid, Rect> result)
    {
        if (node is WorkspacePane pane) { result[pane.PaneId] = rect; return; }
        var split = (WorkspaceSplit)node;
        var ratio = split.FirstPercent / 100d;
        if (split.Axis == WorkspaceAxis.Horizontal)
        {
            var x = rect.Left + (rect.Right-rect.Left)*ratio;
            Add(split.First, rect with { Right=x }, result); Add(split.Second, rect with { Left=x }, result);
        }
        else
        {
            var y = rect.Top + (rect.Bottom-rect.Top)*ratio;
            Add(split.First, rect with { Bottom=y }, result); Add(split.Second, rect with { Top=y }, result);
        }
    }
    private static IEnumerable<WorkspacePane> Leaves(WorkspaceNode n) => n is WorkspacePane p ? [p] : Leaves(((WorkspaceSplit)n).First).Concat(Leaves(((WorkspaceSplit)n).Second));
}
