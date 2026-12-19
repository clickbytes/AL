namespace AL.Desktop;

internal sealed class ThemeSelection
{
    internal TerminalTheme Committed { get; private set; } = TerminalTheme.Carbon;
    internal bool Previewing { get; private set; }

    internal void Commit(TerminalTheme theme)
    {
        if (Previewing) throw new InvalidOperationException("Close the theme preview first.");
        Committed = theme;
    }

    internal async Task PreviewAsync(Func<Task<TerminalTheme?>> choose, Action<TerminalTheme> apply)
    {
        if (Previewing) return;
        Previewing = true;
        try
        {
            if (await choose() is { } selected) Committed = selected;
        }
        finally
        {
            Previewing = false;
            apply(Committed);
        }
    }
}
