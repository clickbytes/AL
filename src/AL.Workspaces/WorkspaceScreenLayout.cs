namespace AL.Workspaces;

[System.Text.Json.Serialization.JsonPolymorphic(TypeDiscriminatorPropertyName = "screenType")]
[System.Text.Json.Serialization.JsonDerivedType(typeof(WorkspaceScreenLeaf), "leaf")]
[System.Text.Json.Serialization.JsonDerivedType(typeof(WorkspaceScreenSplit), "split")]
public abstract record WorkspaceScreenLayout;
public sealed record WorkspaceScreenLeaf(Guid ScreenId) : WorkspaceScreenLayout;
public sealed record WorkspaceScreenSplit(WorkspaceSplitAxis Axis, int FirstPercent,
    WorkspaceScreenLayout First, WorkspaceScreenLayout Second) : WorkspaceScreenLayout;

public static class WorkspaceScreenLayoutExtensions
{
    public static WorkspaceScreenLayout VisibleScreens(this WorkspaceWindowSnapshot window) =>
        window.ScreenLayout ?? new WorkspaceScreenLeaf(window.ActiveTabId);
}

public static class WorkspaceScreenLayoutOperations
{
    public static WorkspaceScreenLayout? ShowBeside(WorkspaceScreenLayout? tree, Guid active, Guid other,
        WorkspaceSplitAxis axis, int percent)
    {
        if (active == Guid.Empty || other == Guid.Empty || active == other || percent is < 10 or > 90 || !Enum.IsDefined(axis)) return null;
        var ids = Leaves(tree).ToArray();
        if (ids.Distinct().Count() != ids.Length || !ids.Contains(active) || ids.Contains(other)) return null;
        return Insert(tree!, active, new WorkspaceScreenSplit(axis, percent, new WorkspaceScreenLeaf(active), new WorkspaceScreenLeaf(other)));
    }

    public static WorkspaceScreenLayout? Collapse(WorkspaceScreenLayout? tree, Guid screen)
    {
        if (tree is null || screen == Guid.Empty || Leaves(tree).Count(id => id == screen) != 1) return null;
        return Remove(tree, screen);
    }

    public static WorkspaceScreenLayout? Move(WorkspaceScreenLayout? tree, Guid screen, Guid target,
        WorkspaceSplitAxis axis, int percent, bool first)
    {
        var all = Leaves(tree).ToArray();
        if (all.Distinct().Count() != all.Length || all.Count(id => id == screen) != 1 || all.Count(id => id == target) != 1)
            return null;
        var remaining = Collapse(tree, screen);
        if (remaining is null || screen == target || !Leaves(remaining).Contains(target) || percent is < 10 or > 90 || !Enum.IsDefined(axis)) return null;
        var pair = first ? new WorkspaceScreenSplit(axis, percent, new WorkspaceScreenLeaf(screen), new WorkspaceScreenLeaf(target))
            : new WorkspaceScreenSplit(axis, percent, new WorkspaceScreenLeaf(target), new WorkspaceScreenLeaf(screen));
        return Insert(remaining, target, pair);
    }

    public static WorkspaceScreenLayout? Select(WorkspaceScreenLayout? tree, Guid screen) =>
        tree is not null && screen != Guid.Empty && Leaves(tree).Count(id => id == screen) == 1 ? tree : null;

    public static IEnumerable<Guid> Leaves(WorkspaceScreenLayout? tree) => tree switch
    {
        WorkspaceScreenLeaf leaf => [leaf.ScreenId],
        WorkspaceScreenSplit split => Leaves(split.First).Concat(Leaves(split.Second)),
        _ => []
    };

    private static WorkspaceScreenLayout Insert(WorkspaceScreenLayout tree, Guid target, WorkspaceScreenLayout pair) => tree switch
    {
        WorkspaceScreenLeaf leaf when leaf.ScreenId == target => pair,
        WorkspaceScreenSplit split => split with { First = Insert(split.First, target, pair), Second = Insert(split.Second, target, pair) },
        _ => tree
    };

    private static WorkspaceScreenLayout? Remove(WorkspaceScreenLayout tree, Guid target) => tree switch
    {
        WorkspaceScreenLeaf leaf when leaf.ScreenId == target => null,
        WorkspaceScreenSplit split => CollapseBranch(split, target),
        _ => tree
    };

    private static WorkspaceScreenLayout? CollapseBranch(WorkspaceScreenSplit split, Guid target)
    {
        var first = Remove(split.First, target);
        var second = Remove(split.Second, target);
        return first is null ? second : second is null ? first : split with { First = first, Second = second };
    }
}
