namespace AL.Desktop;

// Temporary reduced-effects switch on top of the loaded preferences. It never touches the saved settings.
internal sealed class EffectsOverride
{
    private DesktopPreferences? applied;
    private bool? original;

    internal bool Active => applied is not null;

    // First call forces the opposite of the effective setting; a second call restores the original value.
    internal DesktopPreferences Toggle(DesktopPreferences current, bool effectiveReduced)
    {
        if (Restore(current) is { } restored) return restored;
        original = current.ReducedEffects;
        return applied = current with { ReducedEffects = !effectiveReduced };
    }

    // Returns the preferences without the override, or null when nothing was applied or settings replaced them since.
    internal DesktopPreferences? Restore(DesktopPreferences current)
    {
        var mine = applied;
        applied = null;
        return mine is not null && ReferenceEquals(current, mine) ? current with { ReducedEffects = original } : null;
    }
}
