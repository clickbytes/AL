using AL.Workspaces;

internal static class ScreenLayoutChecks
{
    public static void Run()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid(); var c = Guid.NewGuid();
        WorkspaceScreenLayout tree = new WorkspaceScreenLeaf(a);
        tree = WorkspaceScreenLayoutOperations.ShowBeside(tree, a, b, WorkspaceSplitAxis.Horizontal, 60)!;
        tree = WorkspaceScreenLayoutOperations.ShowBeside(tree, a, c, WorkspaceSplitAxis.Vertical, 50)!;
        Require(WorkspaceScreenLayoutOperations.Leaves(tree).Order().SequenceEqual(new[] { a, b, c }.Order()), "three screen tree");
        Require(WorkspaceScreenLayoutOperations.Select(tree, b) is not null, "select visible screen");
        Require(WorkspaceScreenLayoutOperations.Select(tree, Guid.NewGuid()) is null, "reject foreign screen");
        var moved = WorkspaceScreenLayoutOperations.Move(tree, c, b, WorkspaceSplitAxis.Vertical, 40, false);
        Require(moved is not null && WorkspaceScreenLayoutOperations.Leaves(moved).Order().SequenceEqual(new[] { a, b, c }.Order()), "move screen");
        Require(WorkspaceScreenLayoutOperations.Collapse(tree, a) is not null, "collapse screen");
        Require(WorkspaceScreenLayoutOperations.ShowBeside(tree, a, a, WorkspaceSplitAxis.Horizontal, 50) is null, "reject duplicate screen");
        Require(WorkspaceScreenLayoutOperations.ShowBeside(tree, a, Guid.Empty, WorkspaceSplitAxis.Horizontal, 50) is null, "reject empty screen ID");
        Require(WorkspaceScreenLayoutOperations.ShowBeside(tree, a, Guid.NewGuid(), WorkspaceSplitAxis.Horizontal, 9) is null, "reject invalid ratio");
        Console.WriteLine("PASS screen tree operations");
    }

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
