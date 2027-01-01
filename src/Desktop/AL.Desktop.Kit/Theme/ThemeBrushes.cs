using Avalonia.Media;

namespace AL.Desktop;

/// <summary>
/// The colours of one window as brushes that live as long as the window. A control takes a brush once, and a change
/// of the theme reaches it through the colour of that brush.
/// </summary>
internal sealed class ThemeBrushes
{
    internal SolidColorBrush Surface { get; } = new(Color.Parse("#20252E"));
    internal SolidColorBrush Text { get; } = new(Color.Parse("#E1E9F1"));
    internal SolidColorBrush Muted { get; } = new(Color.Parse("#AEBECD"));
    internal SolidColorBrush Accent { get; } = new(Color.Parse("#91DEC5"));
    internal SolidColorBrush Selected { get; } = new();
    internal SolidColorBrush Border { get; } = new();
    internal SolidColorBrush Background { get; } = new();
    internal SolidColorBrush Alert { get; } = new();
    internal SolidColorBrush Warning { get; } = new();

    internal void Apply(TerminalTheme theme, ResolvedAppearance appearance)
    {
        var colors = new ThemeColors(theme);
        Background.Color = Color.Parse(theme.Background);
        Surface.Color = colors.Surface;
        Text.Color = colors.Text;
        Muted.Color = Color.Parse(appearance.Roles.Caption);
        Accent.Color = Color.Parse(theme.Accent);
        Selected.Color = colors.Selected;
        Border.Color = Color.Parse(theme.Border);
        Alert.Color = colors.Danger;
        Warning.Color = colors.Warning;
    }
}
