namespace AL.Desktop;

/// <summary>What a window is drawn in: its theme, the one that a preview shows, and the fonts and colours from both.</summary>
internal sealed class WindowTheme
{
    /// <summary>The theme of Settings, the own theme of the window and a running preview.</summary>
    internal ThemeSelection Selection { get; } = new();

    internal TerminalTheme Committed => Selection.Committed;

    /// <summary>The committed theme, or the one that a preview shows.</summary>
    internal TerminalTheme Shown { get; private set; } = TerminalTheme.All[0];

    /// <summary>Null until the window is drawn for the first time.</summary>
    internal ResolvedAppearance? Appearance { get; private set; }

    internal bool ReducedEffects => Appearance?.ReducedEffects == true;

    /// <summary>The brushes have the new colours. A part with colours or fonts of its own takes them now.</summary>
    internal event Action? Applied;

    internal void Show(TerminalTheme theme, ResolvedAppearance appearance) => (Shown, Appearance) = (theme, appearance);

    internal void RaiseApplied() => Applied?.Invoke();
}
