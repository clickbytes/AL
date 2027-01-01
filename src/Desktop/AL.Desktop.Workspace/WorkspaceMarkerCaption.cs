using System.Text;
using SkiaSharp;

namespace AL.Desktop;

internal static class WorkspaceMarkerCaption
{
    private static readonly Lazy<HashSet<string>> Supported = new(() =>
        WorkspaceMarkerCatalog.All.Where(marker => HasGlyph(marker.Emoji))
            .Select(marker => marker.Id).ToHashSet(StringComparer.Ordinal));

    internal static string Format(string title, string? id, bool monochrome = false)
    {
        if (id is null) return title;
        var marker = WorkspaceMarkerCatalog.Resolve(id);
        var glyph = !monochrome && Supported.Value.Contains(id) ? marker.Emoji : marker.MonochromeFallback;
        return $"{glyph}  {title}";
    }

    private static bool HasGlyph(string emoji)
    {
        foreach (var rune in emoji.EnumerateRunes())
        {
            using var face = SKFontManager.Default.MatchCharacter(rune.Value);
            if (face is null || !face.ContainsGlyph(rune.Value)) return false;
        }
        return true;
    }
}
