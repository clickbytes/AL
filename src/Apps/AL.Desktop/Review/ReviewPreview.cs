using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>Selectable, inert source and patch text. Color is supplementary to the original Git prefixes.</summary>
internal sealed class ReviewPreview : Border
{
    private readonly TerminalTheme theme;
    private readonly ThemeColors colors;
    private readonly ScrollViewer scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
    private SelectableTextBlock? content;

    internal ReviewPreview(TerminalTheme theme)
    {
        this.theme = theme;
        colors = new(theme);
        Background = Brush.Parse(theme.Background);
        BorderBrush = Brush.Parse(theme.Border);
        BorderThickness = new Thickness(1);
        Padding = new Thickness(12);
        Child = scroll;
    }

    internal string? Selection => content?.SelectedText;

    internal void Show(string value, bool patch = false)
    {
        content = new SelectableTextBlock
        {
            Name = "ReviewPreview", FontFamily = new FontFamily("Consolas"),
            Foreground = Brush.Parse(theme.Text), FontSize = 13,
            TextWrapping = patch ? TextWrapping.NoWrap : TextWrapping.Wrap
        };
        AutomationProperties.SetName(content, "Review text");
        if (!patch || value.Length > 65536) content.Text = value;
        else
        {
            var added = new SolidColorBrush(colors.Success);
            var removed = new SolidColorBrush(colors.Danger);
            var heading = new SolidColorBrush(colors.Detail);
            var offset = 0;
            while (offset < value.Length)
            {
                if (content.Inlines!.Count >= 1200) { content.Inlines.Add(new Run(value[offset..])); break; }
                var end = value.IndexOf('\n', offset);
                end = end < 0 ? value.Length : end + 1;
                var line = value[offset..end];
                var brush = line[0] switch
                {
                    '+' => added, '-' => removed, '@' => heading,
                    _ => line.StartsWith("diff --git ", StringComparison.Ordinal) ? heading : content.Foreground
                };
                content.Inlines.Add(new Run(line) { Foreground = brush });
                offset = end;
            }
        }
        scroll.Content = content;
        scroll.Offset = default;
    }
}
