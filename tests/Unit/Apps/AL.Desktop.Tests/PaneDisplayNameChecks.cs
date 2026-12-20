using AL.Desktop;

internal static class PaneDisplayNameChecks
{
    internal static void Run()
    {
        var panes = Enumerable.Range(0, 6).Select(_ => Guid.NewGuid()).ToArray();
        var names = PaneDisplayNames.Resolve([
            (panes[0], null, "PowerShell 7"),
            (panes[1], "Build logs", "PowerShell 7"),
            (panes[2], null, "Command Prompt"),
            (panes[3], null, "PowerShell 7"),
            (panes[4], null, "PowerShell 7"),
            (panes[5], null, null)]);
        var expected = new[] { "PowerShell 7", "Build logs", "Command Prompt", "PowerShell 7 · 2", "PowerShell 7 · 3" };
        if (names.Count != expected.Length || !expected.SequenceEqual(panes.Take(expected.Length).Select(id => names[id])))
            throw new InvalidOperationException("Unnamed duplicate shell labels must follow their pane order and preserve custom names.");
    }
}
