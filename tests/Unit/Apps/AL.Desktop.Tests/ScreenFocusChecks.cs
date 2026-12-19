using AL.Workspaces;
using AL.Desktop;

internal static class ScreenFocusChecks
{
    public static void Run()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid(); var c = Guid.NewGuid();
        var state = new ScreenLayoutState();
        state.Select(a, [a, b, c]);
        Require(state.ShowBeside(a, b, WorkspaceSplitAxis.Horizontal, 60), "show beside");
        Require(state.ShowBeside(a, c, WorkspaceSplitAxis.Vertical, 50), "nested show beside");
        Require(state.Root is WorkspaceScreenSplit { First: WorkspaceScreenSplit { FirstPercent: 50 } }, "nested tree shape");
        Require(state.ToggleMaximize(b) && state.Visible is WorkspaceScreenLeaf { ScreenId: var selected } && selected == b,
            "maximize selection");
        Require(state.ToggleMaximize(b) && !state.IsMaximized, "restore original tree");
        state.Select(c, [a, c]);
        Require(WorkspaceScreenLayoutOperations.Leaves(state.Root).SequenceEqual([a, c]), "prune removed screen");
        var d = Guid.NewGuid();
        state.Select(d, [a, c, d]);
        Require(state.Root is WorkspaceScreenLeaf { ScreenId: var hidden } && hidden == d && !state.IsMaximized,
            "hidden screen shown alone");
        Require(state.ShowBeside(d, a, WorkspaceSplitAxis.Horizontal, 60), "show prior screen beside selection");
        var mapped = ScreenLayoutState.Map(state.Root!, id => id == a ? b : id == d ? c : id);
        Require(WorkspaceScreenLayoutOperations.Leaves(mapped).ToHashSet().SetEquals([b, c]), "remap IDs");
        Require(state.ToggleMaximize(a), "maximize before hidden selection");
        state.Select(c, [a, d, c]);
        Require(state.Root is WorkspaceScreenLeaf { ScreenId: var hiddenWhileMaximized } && hiddenWhileMaximized == c &&
            !state.IsMaximized && state.Visible is WorkspaceScreenLeaf,
            "hidden screen selection while maximized clears maximize");
        Require(!state.ShowBeside(c, c, WorkspaceSplitAxis.Horizontal, 50), "reject duplicate screen");
        Require(!state.ToggleMaximize(Guid.NewGuid()), "reject foreign focus");
        state.Clear();
        Require(state.Root is null && state.Visible is null, "clear state");
        Console.WriteLine("PASS screen state selection, pruning, maximize, remap and invalid operations");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
