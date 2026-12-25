using Avalonia.Controls;
using Avalonia.Threading;

namespace AL.Desktop;

// Both the close button and a failed restore must await the same cleanup.
internal sealed class WindowLifecycle(Func<Task> cleanup, Action close, Action beforeClosing)
{
    private readonly TaskCompletionSource completed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool canClose;
    internal bool IsClosing { get; private set; }

    internal void OnClosing(object? sender, WindowClosingEventArgs args)
    {
        if (canClose) return;
        args.Cancel = true;
        if (!IsClosing) _ = UiCommand.RunAsync(CloseAsync, "Close window");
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
