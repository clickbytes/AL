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

    public WorkspacePane? Neighbor(Guid paneId, WorkspaceAxis axis, bool forward) =>
        ValidAxis(axis) ? FindNeighbor(Root, paneId, axis, forward) : null;

    private static WorkspacePane? FindNeighbor(WorkspaceNode node, Guid paneId, WorkspaceAxis axis, bool forward)
    {
        if (node is not WorkspaceSplit split) return null;
        bool inFirst = FindNode(split.First, paneId) is WorkspacePane;
        bool inSecond = FindNode(split.Second, paneId) is WorkspacePane;
        if (!inFirst && !inSecond) return null;
        var own = inFirst ? split.First : split.Second;
        var neighbor = FindNeighbor(own, paneId, axis, forward);
        if (neighbor is not null || split.Axis != axis || inFirst != forward) return neighbor;
        var opposite = Leaves(inFirst ? split.Second : split.First);
        return forward ? opposite.First() : opposite.Last();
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
