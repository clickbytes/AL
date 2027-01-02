using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>One FIFO per window. Cancelling a transfer advances the queue. Closing stops every request.</summary>
internal sealed class FileCopies
{
    private sealed record Request(CancellationTokenSource Stop, string Label)
    {
        internal TaskCompletionSource Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private readonly List<Request> queue = [];
    private BusyIndicator.Operation? active;
    private Task? worker;

    internal bool Running => queue.Count > 0;
    internal int Waiting => Math.Max(0, queue.Count - 1);
    internal Task Finished => Task.WhenAll(queue.Select(item => item.Done.Task));

    internal async Task<string> RunAsync(FileTransfer transfer, BusyIndicator indicator, string message)
    {
        var before = queue.LastOrDefault()?.Done.Task;
        using var stop = new CancellationTokenSource();
        var request = new Request(stop, message);
        transfer = transfer with
        {
            Sources = [.. transfer.Sources],
            ExpectedFolders = transfer.ExpectedFolders?.ToHashSet(StringComparer.Ordinal)
        };
        queue.Add(request);
        ShowQueue();
        try
        {
            if (before is not null) await before;
            if (stop.IsCancellationRequested) return transfer.Run(cancellation: stop.Token);
            using var activity = indicator.Begin(message, 100);
            active = activity;
            ShowQueue();
            using var cancel = CopyCancelButton.Beside(indicator, stop.Cancel);
            var work = Task.Run(() => transfer.Run(activity.Report, stop.Token));
            worker = work;
            return await work;
        }
        finally
        {
            active = null;
            worker = null;
            queue.Remove(request);
            request.Done.TrySetResult();
        }
    }

    private void ShowQueue()
    {
        if (active is not null)
            active.Message = Waiting == 0 ? queue[0].Label : $"{queue[0].Label} · {Waiting} queued";
    }

    internal void Cancel()
    {
        foreach (var request in queue.ToArray()) request.Stop.Cancel();
    }

    internal void StopWith(Window window)
    {
        window.Closing += (_, e) =>
        {
            if (e.CloseReason != WindowCloseReason.OSShutdown || !Running) return;
            Cancel();
            // The dispatcher cannot run while Windows waits. Only the worker can still own a temporary file.
            if (worker is { } current) Task.WaitAny([current], TimeSpan.FromSeconds(2));
        };
        window.Closed += (_, _) => Cancel();
    }
}
