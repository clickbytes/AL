using Avalonia.Controls;
using Avalonia.Threading;

namespace AL.Desktop;

// Both the close button and a failed restore must await the same cleanup.
internal sealed class WindowLifecycle(Func<Task> cleanup, Action close, Func<Task<bool>>? canLeave = null)
{
    private readonly TaskCompletionSource completed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool canClose;
    private bool checking;
    internal bool IsClosing { get; private set; }

    internal void OnClosing(object? sender, WindowClosingEventArgs args)
    {
        if (canClose) return;
        args.Cancel = true;
        if (!checking && !IsClosing) _ = UiCommand.RunAsync(RequestCloseAsync, "Close window");
    }

    private async Task RequestCloseAsync()
    {
        checking = true;
        try
        {
            if (canLeave is null || await canLeave()) await CloseAsync();
        }
        finally { checking = false; }
    }

    internal Task CloseAsync()
    {
        if (!IsClosing)
        {
            IsClosing = true;
            _ = FinishAsync();
        }
        return completed.Task;
    }

    private async Task FinishAsync()
    {
        try { await cleanup(); }
        catch (Exception failure)
        {
            System.Diagnostics.Trace.TraceWarning("Window cleanup failed: {0}", failure.Message);
        }
        finally
        {
            Dispatcher.UIThread.Post(() =>
            {
                canClose = true;
                try { close(); }
                finally { completed.TrySetResult(); }
            });
        }
    }
}
