using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal static class ConfirmationDialog
{
    internal static Task<bool> ShowAsync(Window owner, TerminalTheme theme, string title, string message, string action)
    {
        var host = AlDialogHost.For(owner);
        var text = Brush.Parse(theme.Text);
        var cancel = new Button { Content = "Cancel" };
        var accept = new Button { Content = action };
        WorkspaceStyle.OutlineAction(cancel, text, Brush.Parse(theme.Border));
        bool destructive = action == "End terminal" || action.StartsWith("Delete ", StringComparison.Ordinal);
        var surface = Color.Parse(theme.Surface);
        var light = surface.R + surface.G + surface.B > 3 * 128;
        var emphasis = Brush.Parse(destructive ? light ? "#893A26" : "#FFB399" : theme.Accent);
        WorkspaceStyle.OutlineAction(accept, emphasis, emphasis);
        cancel.IsCancel = true;
        cancel.MinWidth = accept.MinWidth = 80;
        var window = new Window
        {
            Title = title, Width = 380, SizeToContent = SizeToContent.Height, CanResize = false,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brush.Parse(theme.Surface),
            Content = new StackPanel
            {
                Margin = new Thickness(18), Spacing = 16,
                Children =
                {
                    new ScrollViewer
                    {
                        MaxHeight = 320,
                        Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Foreground = text, FontSize = 13 }
                    },
                    new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, Orientation = Orientation.Horizontal, Spacing = 8, Children = { cancel, accept } }
                }
            }
        };
        accept.IsDefault = !destructive;
        cancel.Click += (_, _) => host.Close(window);
        accept.Click += (_, _) => host.Close(window, true);
        return host.ShowAsync<bool>(window, theme, () => cancel.Focus());
    }

}
