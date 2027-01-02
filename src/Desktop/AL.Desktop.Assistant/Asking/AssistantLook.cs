using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>The colors of Ask AL and the controls that its views share.</summary>
internal sealed record AssistantLook(IBrush Text, IBrush Muted, IBrush Accent, IBrush Border, IBrush Alert,
    IBrush Background)
{
    internal Button Button(string label, Func<Task> click, string name)
    {
        var control = WorkspaceButtonStyle.CreateOutline(label, Text, Border, name);
        control.Margin = new Thickness(0, 0, 3, 2);
        control.Click += (_, _) => _ = UiCommand.RunAsync(click, label);
        return control;
    }

    internal static TextBlock Label(string value, IBrush color) => new()
    {
        Text = value, Foreground = color, TextWrapping = TextWrapping.Wrap, FontSize = WorkspaceStyle.FontSize
    };
}
