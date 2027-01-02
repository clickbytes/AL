using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>Render a name with the Git snapshot and the literal part of a name filter, without re-running regexes.</summary>
internal static class FileNameLabel
{
    internal static TextBlock Create(FileEntry entry, FilesPalette colors, FileQuery? query, string? git)
    {
        var label = new TextBlock
        {
            FontWeight = entry.IsFolder ? FontWeight.SemiBold : FontWeight.Normal,
            Foreground = entry.IsFolder ? colors.Accent : colors.Text,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var name = entry.Name;
        var literal = query is { Pattern: false, Contents: false } ? query.Text.Trim('*', '?') : "";
        var start = literal.Length == 0 ? -1 : name.IndexOf(literal,
            query?.MatchCase == true ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
        var suffix = entry.MatchLine > 0 ? $":{entry.MatchLine}" : "";
        if (git is null && start == -1)
        {
            label.Text = name + suffix;
            return label;
        }
        var runs = label.Inlines!;
        if (git is not null) runs.Add(new Run($"[{git}] ") { Foreground = colors.Accent, FontWeight = FontWeight.Bold });
        if (start < 0) runs.Add(new Run(name));
        else
        {
            runs.Add(new Run(name[..start]));
            runs.Add(new Run(name.Substring(start, literal.Length))
                { Foreground = colors.Accent, FontWeight = FontWeight.Bold, TextDecorations = TextDecorations.Underline });
            runs.Add(new Run(name[(start + literal.Length)..]));
        }
        if (suffix.Length > 0) runs.Add(new Run(suffix) { Foreground = colors.Muted });
        return label;
    }
}
