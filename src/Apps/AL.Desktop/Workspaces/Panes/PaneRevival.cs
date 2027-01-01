namespace AL.Desktop;

/// <summary>
/// A connection tries only once by itself to come back. When the window has its own connection again, the panes that
/// stayed without theirs take their terminals up again.
/// </summary>
internal static class PaneRevival
{
    internal static void Watch(SessionController link, Func<IEnumerable<Pane>> panes)
    {
        var connected = link.Connected;
        link.Changed += () =>
        {
            var returned = !connected && link.Connected;
            connected = link.Connected;
            if (returned) foreach (var pane in panes().ToArray()) pane.Revive();
        };
    }
}
