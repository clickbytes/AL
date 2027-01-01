using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal static class VoiceButton
{
    internal const string Hint = "Start STT (speech to text) · Tap the shortcut to toggle or hold to talk";

    internal static Button Configure(Button microphone, ThemeBrushes brushes, Func<Task> start)
    {
        var label = new TextBlock
        {
            Text = "STT", FontSize = WorkspaceStyle.FontSize, Foreground = brushes.Accent,
            FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis
        };
        microphone.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 5,
            Children = { WorkspaceStyle.Icon(WorkspaceIcon.Microphone), label }
        };
        microphone.Foreground = brushes.Accent;
        microphone.Width = double.NaN;
        microphone.Height = 22;
        microphone.Padding = new Thickness(7, 0);
        microphone.Margin = new Thickness(3, 0);
        microphone.BorderThickness = new Thickness(1);
        microphone.BorderBrush = brushes.Border;
        microphone.Click += (_, _) => _ = UiCommand.RunAsync(start, Hint);
        return microphone;
    }
}
