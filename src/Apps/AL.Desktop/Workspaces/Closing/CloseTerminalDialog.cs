using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

// Cancel is the default value, so that Esc, the backdrop and a closing window answer with it.
internal enum CloseAnswer { Cancel, End, Background }

internal static class CloseTerminalDialog
{
    internal static Task<CloseAnswer> ShowAsync(Window owner, TerminalTheme theme, string title, string message,
        string endLabel)
    {
        var host = AlDialogHost.For(owner);
        var end = WorkspaceButtonStyle.CreateThemed(endLabel, WorkspaceButtonVariant.Danger, theme);
        var background = WorkspaceButtonStyle.CreateThemed("Move to background", WorkspaceButtonVariant.Secondary, theme);
        var cancel = WorkspaceButtonStyle.CreateThemed("Cancel", WorkspaceButtonVariant.Secondary, theme);
        cancel.IsCancel = true;
        cancel.IsDefault = true;
        end.MinWidth = background.MinWidth = cancel.MinWidth = WorkspaceButtonStyle.ActionMinWidth;
        var window = new Window
        {
            Title = title, Width = 460, SizeToContent = SizeToContent.Height, CanResize = false,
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
                        Content = new TextBlock
                        {
                            Text = message, TextWrapping = TextWrapping.Wrap, Foreground = Brush.Parse(theme.Text), FontSize = 13
                        }
                    }),
                    new WrapPanel
                    {
                        HorizontalAlignment = HorizontalAlignment.Right, ItemSpacing = 8, LineSpacing = 8,
                        Children = { end, background, cancel }
                    }
                }
            }
        };
        end.Click += (_, _) => host.Close(window, CloseAnswer.End);
        background.Click += (_, _) => host.Close(window, CloseAnswer.Background);
        cancel.Click += (_, _) => host.Close(window, CloseAnswer.Cancel);
        return host.ShowAsync<CloseAnswer>(window, theme, () => cancel.Focus());
    }
}
