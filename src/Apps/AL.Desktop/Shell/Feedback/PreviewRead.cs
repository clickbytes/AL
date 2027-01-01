using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

// Keep fast preview reads silent. Dismissing a slow preview abandons only the
// presentation. A background decoder still owns its buffers until it returns.
internal static class PreviewRead
{
    internal static async Task<T?> RunAsync<T>(TerminalWindow owner, string title, string phase,
        Task<T> read, Func<bool>? current) where T : class
    {
        if (!read.IsCompleted && await Task.WhenAny(read, Task.Delay(180)) != read)
        {
            if (!owner.IsVisible || current?.Invoke() == false || AlDialogHost.For(owner).IsOpen)
            {
                _ = DiscardAsync(read);
                return null;
            }
            var close = WorkspaceButtonStyle.CreateAction("Close", WorkspaceButtonVariant.Secondary);
            close.IsCancel = true;
            var ink = Brush.Parse(owner.DialogTheme.Text);
            var activity = new BusyIndicator(ink, WorkspaceStyle.Label(phase, ink)) { Name = "PreviewActivity" };
            var dialog = new Window
            {
                Title = title, Width = 480,
                Content = new StackPanel { Margin = new Thickness(16), Spacing = 14, Children = { activity, close } }
            };
            close.Click += (_, _) => owner.CloseAlDialog(dialog);
            var dismissed = owner.ShowAlDialogAsync<bool>(dialog, () => close.Focus());
            using var loading = activity.Begin(phase);
            await Task.WhenAny(read, dismissed);
            if (dismissed.IsCompleted || !owner.IsAlDialogOpen(dialog))
            {
                _ = DiscardAsync(read);
                return null;
            }
            owner.CloseAlDialog(dialog);
        }
        return await read;
    }

    private static async Task DiscardAsync<T>(Task<T> read)
    {
        try { if (await read is IDisposable resource) resource.Dispose(); }
        catch (Exception) when (read.IsFaulted || read.IsCanceled)
        {
            // The preview was dismissed or its source changed. Observe the
            // read error without replacing the new view's result.
        }
    }
}
