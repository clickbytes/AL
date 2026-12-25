namespace AL.Desktop;

/// <summary>What the preview list of one window was asked to use. A null theme follows Settings.</summary>
internal readonly record struct ThemeChoice(TerminalTheme? Own);

/// <summary>The theme of one window: its own one, or the one from Settings.</summary>
internal sealed class ThemeSelection
{
    internal TerminalTheme Settings { get; private set; } = TerminalTheme.Carbon;
    internal TerminalTheme? Own { get; private set; }
    internal TerminalTheme Committed => Own ?? Settings;
    internal bool Previewing { get; private set; }

    internal void Follow(TerminalTheme settings) => Settings = settings;

    internal void Commit(TerminalTheme? own)
    {
        if (Previewing) throw new InvalidOperationException("Close the theme preview first.");
        Own = own;
    }

    internal async Task PreviewAsync(Func<Task<ThemeChoice?>> choose, Action<TerminalTheme> apply)
    {
        if (Previewing) return;
        Previewing = true;
        try
        {
            if (await choose() is { } choice) Own = choice.Own;
        }
        finally
        {
            Previewing = false;
            apply(Committed);
        }
    }
}
