using Avalonia.Controls;
using Avalonia.Threading;

namespace AL.Desktop;

// Both the close button and a failed restore must await the same cleanup.
/// <param name="mayClose">
/// Asks the person before the window closes. Its token is cancelled when the operating system shuts down, which lets
/// the close go ahead.
/// </param>
internal sealed class WindowLifecycle(Func<Task> cleanup, Action close, Action beforeClosing,
    Func<CancellationToken, Task<bool>>? mayClose = null)
{
    private readonly TaskCompletionSource completed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource shutdown = new();
    private bool canClose;
    private bool asking;
    internal bool IsClosing { get; private set; }

    internal void OnClosing(object? sender, WindowClosingEventArgs args)
    {
        if (canClose) return;
        args.Cancel = true;
        if (args.CloseReason == WindowCloseReason.OSShutdown) shutdown.Cancel();
        if (!asking && !IsClosing) _ = UiCommand.RunAsync(RequestCloseAsync, "Close window");
    }

    private async Task RequestCloseAsync()
    {
        asking = true;
        try
        {
            if (mayClose is null || shutdown.IsCancellationRequested || await mayClose(shutdown.Token))
                await CloseAsync();
        }
        finally { asking = false; }
    }

    internal Task CloseAsync()
    {
        if (!IsClosing)
        {
            // Nothing is saved any more once the window is closing.
            try { beforeClosing(); }
            catch (Exception failure)
            {
                System.Diagnostics.Trace.TraceWarning("Saving before close failed: {0}", failure.Message);
            }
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
