namespace AL.Desktop;

/// <summary>The commands that were last run from the palette of one window, newest first.</summary>
internal sealed class PaletteRecents
{
    internal const int Capacity = 5;
    private readonly List<(string, Guid?, string?)> run = [];

    internal void Record(WorkspaceCommand command)
    {
        run.Remove(command.RecentKey);
        run.Insert(0, command.RecentKey);
        if (run.Count > Capacity) run.RemoveAt(Capacity);
    }

    /// <summary>Zero for the command that ran last; the largest number for one that is not remembered.</summary>
    internal int Age(WorkspaceCommand command)
    {
        var index = run.IndexOf(command.RecentKey);
        return index < 0 ? int.MaxValue : index;
    }
}
