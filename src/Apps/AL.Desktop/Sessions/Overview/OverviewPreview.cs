using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal static class OverviewPreview
{
    internal static Task<bool> ShowAsync(IDialogs dialogs, IBrush muted, double height, SessionOverviewRow row,
        TerminalFrame frame)
    {
        var preview = new TerminalView
        {
            Name = "OverviewPreviewFrame", ColorTheme = dialogs.Theme, CanWrite = false,
            IsHitTestVisible = false, Focusable = false,
            Width = frame.Columns * TerminalGrid.CellWidth + 2 * TerminalGrid.Inset,
            Height = frame.Rows * TerminalGrid.CellHeight + 2 * TerminalGrid.Inset
        };
        preview.Show(frame);
        var dismiss = WorkspaceButtonStyle.CreateAction("Close", WorkspaceButtonVariant.Secondary);
        var open = WorkspaceButtonStyle.CreateAction("Open terminal", WorkspaceButtonVariant.Primary);
        var dialog = new Window
        {
            Title = $"Preview · {row.Model.Title} · PID {row.Pid}",
            Width = Math.Min(960, Math.Max(360, preview.Width + 40)),
            Content = new StackPanel
            {
                Margin = new Thickness(18), Spacing = 12,
                Children =
                {
                    new TextBlock { Text = "Read-only copy", Foreground = muted, FontSize = WorkspaceStyle.FontSize },
                    new Viewbox { Child = preview, Stretch = Stretch.Uniform,
                        MaxHeight = Math.Max(140, height * .65) },
                    new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8, Children = { dismiss, open } }
                }
            }
        };
        dismiss.Click += (_, _) => dialogs.Close(dialog);
        open.Click += (_, _) => dialogs.Close(dialog, true);
        return dialogs.ShowAsync<bool>(dialog, () => dismiss.Focus());
    }
}
