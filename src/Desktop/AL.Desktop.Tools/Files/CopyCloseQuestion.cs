using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AL.Desktop;

/// <summary>A window that closes would leave its copies without Cancel, so it asks about them first.</summary>
internal static class CopyCloseQuestion
{
    /// <summary>True when the window may close: no copy runs, or the copies were cancelled and have ended.</summary>
    internal static async Task<bool> AllowsAsync(Window window, TerminalTheme theme, IEnumerable<FileCopies> copies,
        CancellationToken systemShutsDown)
    {
        var busy = copies.Where(copy => copy.Running).ToArray();
        if (busy.Length == 0) return true;
        // A window that nobody sees cannot ask. It closes when its copies are done.
        if (window.IsVisible)
        {
            if (!await AskAsync(window, theme, systemShutsDown)) return false;
            foreach (var copy in busy) copy.Cancel();
        }
        try { await Task.WhenAll(busy.Select(copy => copy.Finished)); }
        // The copy says itself what failed.
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { }
        return true;
    }

    private static async Task<bool> AskAsync(Window window, TerminalTheme theme, CancellationToken systemShutsDown)
    {
        var host = AlDialogHost.For(window);
        // A question that is still open is answered with Cancel, so that nothing of it happens.
        host.Cancel();
        var wait = WorkspaceButtonStyle.CreateThemed("Wait", WorkspaceButtonVariant.Secondary, theme);
        var stop = WorkspaceButtonStyle.CreateThemed("Cancel copy and close", WorkspaceButtonVariant.Danger, theme);
        wait.IsCancel = true;
        wait.MinWidth = stop.MinWidth = WorkspaceButtonStyle.ActionMinWidth;
        var dialog = new Window
        {
            Title = "Files are being copied", Width = 420, SizeToContent = SizeToContent.Height, CanResize = false,
            Content = new StackPanel
            {
                Margin = new Thickness(18), Spacing = 16,
                Children =
                {
                    new TextBlock
                    {
                        Text = "Wait for the copy to finish, or cancel it and close. " +
                            "Files that are already copied stay.",
                        TextWrapping = TextWrapping.Wrap, Foreground = Brush.Parse(theme.Text), FontSize = 13
                    },
                    new StackPanel
                    {
                        HorizontalAlignment = HorizontalAlignment.Right, Orientation = Orientation.Horizontal,
                        Spacing = 8, Children = { wait, stop }
                    }
                }
            }
        };
        wait.Click += (_, _) => host.Close(dialog, false);
        stop.Click += (_, _) => host.Close(dialog, true);
        // Windows does not wait for an answer when it shuts down.
        using var shutdown = systemShutsDown.Register(() => Dispatcher.UIThread.Post(() => host.Close(dialog, true)));
        return await host.ShowAsync<bool>(dialog, theme, () => wait.Focus());
    }
}
