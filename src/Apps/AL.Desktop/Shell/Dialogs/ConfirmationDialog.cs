using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal enum ConfirmationKind { Neutral, Destructive }

internal static class ConfirmationDialog
{
    internal static Task<bool> ShowAsync(Window owner, TerminalTheme theme, string title, string message,
        string action, ConfirmationKind kind, WorkspaceIcon? icon = null)
    {
        var host = AlDialogHost.For(owner);
        var text = Brush.Parse(theme.Text);
        bool destructive = kind == ConfirmationKind.Destructive;
        var cancel = WorkspaceButtonStyle.CreateThemed("Cancel", WorkspaceButtonVariant.Secondary, theme);
        var accept = WorkspaceButtonStyle.CreateThemed(action, destructive ? WorkspaceButtonVariant.Danger : WorkspaceButtonVariant.Primary, theme);
        if (icon is { } glyph) WorkspaceButtonStyle.SetIcon(accept, glyph);
        cancel.IsCancel = true;
        cancel.MinWidth = accept.MinWidth = WorkspaceButtonStyle.ActionMinWidth;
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
                    new ScrollEdgeShadows(new ScrollViewer
                    {
                        MaxHeight = 320,
                        Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Foreground = text, FontSize = 13 }
                    }),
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
