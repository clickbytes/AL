using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class TabChrome(ThemeBrushes colors, WindowTheme theme, AgentStateBrushes agents,
    Func<string, WorkspaceButtonVariant, Button> create)
{
    internal ThemeBrushes Colors { get; } = colors;
    internal WindowTheme Theme { get; } = theme;
    internal AgentStateBrushes Agents { get; } = agents;

    internal Button Button()
    {
        var button = create("", WorkspaceButtonVariant.Ghost);
        WorkspaceStyle.Compact(button);
        return button;
    }

    internal static TextBlock Label(string text, double size, IBrush brush, FontWeight weight = FontWeight.Normal) =>
        new() { Text = text, FontSize = size, Foreground = brush, FontWeight = weight, TextTrimming = TextTrimming.CharacterEllipsis };

    internal Button Close(string name, string label, double height)
    {
        var close = Button();
        close.Name = name;
        close.Content = WorkspaceStyle.Icon(WorkspaceIcon.Close);
        ToolTip.SetTip(close, label);
        AutomationProperties.SetName(close, label);
        close.Background = Brushes.Transparent;
        close.Foreground = Colors.Text;
        close.Padding = new Thickness(0);
        close.MinHeight = close.MinWidth = 0;
        close.Height = height;
        close.Width = 22;
        return close;
    }
}
