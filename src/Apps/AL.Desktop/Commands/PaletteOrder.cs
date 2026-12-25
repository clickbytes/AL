namespace AL.Desktop;

/// <summary>The list of an empty query: the recent commands, then the commands of each group.</summary>
internal static class PaletteOrder
{
    private const string Recent = "Recent";
    private static readonly PaletteCategory[] Groups =
    [
        PaletteCategory.Terminal, PaletteCategory.Pane, PaletteCategory.Screen, PaletteCategory.Session,
        PaletteCategory.Project, PaletteCategory.Window, PaletteCategory.App, PaletteCategory.Dev
    ];

    /// <returns>The commands, and for the first one of each group the heading above it.</returns>
    internal static (WorkspaceCommand[] Commands, string?[] Headings) Grouped(
        IReadOnlyList<WorkspaceCommand> commands, PaletteRecents recents)
    {
        var ordered = new List<WorkspaceCommand>();
        var headings = new List<string?>();
        Add(Recent, commands.Where(command => recents.Age(command) != int.MaxValue).OrderBy(recents.Age));
        foreach (var group in Groups)
            Add(group.ToString(), commands.Where(command =>
                command.Category == group && recents.Age(command) == int.MaxValue));
        return (ordered.ToArray(), headings.ToArray());

        void Add(string heading, IEnumerable<WorkspaceCommand> items)
        {
            var first = true;
            foreach (var command in items.OrderBy(command => command.UnavailableReason is not null))
            {
                ordered.Add(command);
                headings.Add(first ? heading : null);
                first = false;
            }
        }
    }
}
