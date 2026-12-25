using Avalonia.Media;

namespace AL.Desktop;

/// <summary>The brushes of a pane window. A window that changes theme changes their colours.</summary>
internal sealed class PaneWindowBrushes
{
    internal SolidColorBrush Surface { get; } = new();
    internal SolidColorBrush Border { get; } = new();
    internal SolidColorBrush Text { get; } = new();
    internal SolidColorBrush Muted { get; } = new();
    private readonly SolidColorBrush success = new();
    private readonly SolidColorBrush warning = new();
    private readonly SolidColorBrush failure = new();

    internal StatusBarBrushes StatusBar => new(Surface, Border, Text, Muted, success, warning, failure);

    internal void Apply(TerminalTheme theme, ThemeColors colors)
    {
        Surface.Color = Color.Parse(theme.Surface);
        Border.Color = Color.Parse(theme.Border);
        Text.Color = Color.Parse(theme.Text);
        Muted.Color = Color.Parse(theme.Muted);
        success.Color = colors.Success;
        warning.Color = colors.Warning;
        failure.Color = colors.Danger;
    }
}
