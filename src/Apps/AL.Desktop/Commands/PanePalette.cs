namespace AL.Desktop;

internal static class PanePalette
{
    internal static IEnumerable<WorkspaceCommand> Layout(int paneCount, bool primary,
        Func<WorkspaceAxis, Task> split, Func<bool, Task> move, Action swap)
    {
        yield return new("Split right", "", () => split(WorkspaceAxis.Horizontal));
        yield return new("Split down", "", () => split(WorkspaceAxis.Vertical));
        if (primary)
        {
            if (paneCount > 1)
                yield return new("Move active pane to new screen", "", () => move(false));
            yield return new("Move active pane to new window", "", () => move(true));
        }
        yield return new("Swap active pane with next", "", () =>
        {
            swap();
            return Task.CompletedTask;
        });
    }

    internal static IEnumerable<WorkspaceCommand> FontSizes(Action<int> setSize)
    {
        foreach (var size in new[] { 12, 14, 16, 18, 20 })
            yield return new($"Font size · {size} DIP", "", () =>
            {
                setSize(size);
                return Task.CompletedTask;
            });
    }
}
