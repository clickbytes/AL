using System.Collections.Concurrent;
using SkiaSharp;

namespace AL.Desktop;

/// <summary>
/// The faces of one fixed-width family, and the faces of other families for characters that it lacks. A drawing that
/// is still under way retains them while the view already uses another family.
/// </summary>
internal sealed class TerminalFonts
{
    // Asking Windows for a face that has a character costs far more than drawing it.
    private readonly ConcurrentDictionary<int, SKTypeface?> others = new();
    private int references = 1;

    private TerminalFonts(string family, SKTypeface regular, SKTypeface bold) =>
        (Family, Regular, Bold) = (family, regular, bold);

    internal string Family { get; }
    internal SKTypeface Regular { get; }
    internal SKTypeface Bold { get; }

    /// <returns>Null when the family is not installed or its characters have different widths.</returns>
    internal static TerminalFonts? Create(string family)
    {
        var regular = SKTypeface.FromFamilyName(family);
        var bold = SKTypeface.FromFamilyName(family, SKFontStyle.Bold);
        if (regular is not null && bold is not null && IsMonospaced(regular) &&
            string.Equals(regular.FamilyName, family, StringComparison.OrdinalIgnoreCase))
            return new(regular.FamilyName, regular, bold);
        regular?.Dispose();
        bold?.Dispose();
        return null;
    }

    internal static bool IsMonospaced(SKTypeface face)
    {
        using var font = new SKFont(face, 16);
        var narrow = font.GetGlyph('i');
        var wide = font.GetGlyph('W');
        return narrow != 0 && wide != 0 && Math.Abs(font.MeasureText([narrow]) -
            font.MeasureText([wide])) < 0.1f;
    }

    /// <summary>A face that has a character which <paramref name="face"/> lacks, or null.</summary>
    internal SKTypeface? Other(SKTypeface face, int character) =>
        character <= 127 || face.GetGlyph(character) != 0 ? null
            : others.GetOrAdd(character, static missing => SKFontManager.Default.MatchCharacter(missing));

    internal TerminalFonts Retain()
    {
        Interlocked.Increment(ref references);
        return this;
    }

    internal void Release()
    {
        if (Interlocked.Decrement(ref references) != 0) return;
        Regular.Dispose();
        Bold.Dispose();
        foreach (var other in others.Values) other?.Dispose();
    }
}
