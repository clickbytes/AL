namespace AL.Desktop;

// A restored layout can contain a mix of live observers, writers and saved placeholders.
// Count panes, including distinct views of the same process, just as they appear on screen.
internal readonly record struct RestoreOutcome(int Ready, int ReadOnly, int Syncing, int Unavailable)
{
    internal static RestoreOutcome Inspect(IEnumerable<SessionController> panes)
    {
        int ready = 0, observing = 0, syncing = 0, unavailable = 0;
        foreach (var pane in panes)
        {
            if (pane.Reconnecting) syncing++;
            else if (pane.Current is not { Exited: false } live) unavailable++;
            else if (!live.CanWrite) observing++;
            else if (pane.CanWrite) ready++;
            else syncing++;
        }
        return new(ready, observing, syncing, unavailable);
    }

    internal string Describe(bool resume)
    {
        var title = resume ? "Session restored" : "Layout restored";
        var counts = new List<string>(4);
        if (Ready > 0) counts.Add($"{Ready} ready");
        if (ReadOnly > 0) counts.Add($"{ReadOnly} read-only");
        if (Syncing > 0) counts.Add($"{Syncing} syncing");
        if (Unavailable > 0) counts.Add($"{Unavailable} unavailable");
        return counts.Count == 0 ? title + "." : title + " · " + string.Join(" · ", counts);
    }

    internal NoticeSeverity Severity => ReadOnly + Unavailable + Syncing > 0
        ? NoticeSeverity.Information : NoticeSeverity.Success;
}
