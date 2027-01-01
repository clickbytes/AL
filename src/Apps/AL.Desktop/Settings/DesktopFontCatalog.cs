using SkiaSharp;

namespace AL.Desktop;

internal sealed class DesktopFontCatalog
{
    private static readonly Lazy<DesktopFontCatalog> Local = new(() => new());
    internal static DesktopFontCatalog Installed => Local.Value;

    internal IReadOnlySet<string> UiFamilies { get; } = SKFontManager.Default.FontFamilies
        .ToHashSet(StringComparer.OrdinalIgnoreCase);
    internal IReadOnlySet<string> TerminalFamilies => monospace.Value;
    private readonly Lazy<HashSet<string>> monospace;

    private DesktopFontCatalog()
    {
        monospace = new(() => UiFamilies.Where(IsMonospace).ToHashSet(StringComparer.OrdinalIgnoreCase));
    }

    private static bool IsMonospace(string family)
    {
        using var face = SKTypeface.FromFamilyName(family);
        return face is not null && TerminalPainter.IsMonospaced(face);
    }

    internal ResolvedAppearance Resolve(TerminalTheme theme, DesktopPreferences preferences)
    {
        // Opening a terminal with the built-in family should not open every installed font.
        var standard = theme.Roles.DefaultTerminalFamily;
        if (!monospace.IsValueCreated && preferences.TerminalFamily is null && UiFamilies.Contains(standard))
            return AppearanceResolver.Resolve(theme, preferences.Appearance, UiFamilies,
                new HashSet<string>(StringComparer.OrdinalIgnoreCase) { standard });
        return AppearanceResolver.Resolve(theme, preferences.Appearance, UiFamilies, TerminalFamilies);
    }
}
