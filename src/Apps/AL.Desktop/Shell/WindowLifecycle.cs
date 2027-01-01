using Avalonia.Controls;
using Avalonia.Threading;

namespace AL.Desktop;

// Both the close button and a failed restore must await the same cleanup.
/// <param name="phases">Where the window is closing: asked first, committed when the cleanup starts.</param>
/// <param name="mayClose">
/// Asks the person before the window closes. Its token is cancelled when the operating system shuts down, which lets
/// the close go ahead.
/// </param>
internal sealed class WindowLifecycle(WindowPhases phases, Func<Task> cleanup, Action close, Action beforeClosing,
    Func<CancellationToken, Task<bool>>? mayClose = null)
{
    private readonly TaskCompletionSource completed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource shutdown = new();
    private bool canClose;
    private bool asking;
    private bool IsClosing => phases.IsClosing;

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
        // Withdrawn when the person says cancel.
        phases.TryEnter(WindowPhase.Closing, out var question, out _);
        try
        {
            if (mayClose is null || shutdown.IsCancellationRequested || await mayClose(shutdown.Token))
                await CloseAsync();
        }
        finally
        {
            question?.Dispose();
            asking = false;
        }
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
            if (phases.TryEnter(WindowPhase.Closing, out var committed, out _)) committed.Commit();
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
