using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>The copies and moves that one window runs. Each one shows Cancel beside its progress.</summary>
internal sealed class FileCopies
{
    private readonly List<(CancellationTokenSource Stop, Task Work)> running = [];

    internal bool Running => running.Count > 0;

    /// <summary>Ends when no copy runs that ran at the time of the call.</summary>
    internal Task Finished => Task.WhenAll(running.Select(copy => copy.Work));

    /// <summary>Runs a transfer off the window thread, with its progress by bytes in the indicator.</summary>
    internal async Task<string> RunAsync(FileTransfer transfer, BusyIndicator indicator, string message)
    {
        using var stop = new CancellationTokenSource();
        using var activity = indicator.Begin(message, 100);
        using var cancel = CopyCancelButton.Beside(indicator, stop.Cancel);
        var work = Task.Run(() => transfer.Run(activity.Report, stop.Token));
        var copy = (stop, (Task)work);
        running.Add(copy);
        try { return await work; }
        finally { running.Remove(copy); }
    }

    internal void Cancel()
    {
        foreach (var copy in running.ToArray()) copy.Stop.Cancel();
    }

    /// <summary>
    /// A window can go without a question, when Windows shuts down or AL closes it. Its copies stop then.
    /// </summary>
    internal void StopWith(Window window)
    {
        window.Closing += (_, e) =>
        {
            if (e.CloseReason != WindowCloseReason.OSShutdown || !Running) return;
            Cancel();
            // The process can be ended right after this, so the temporary file has to be gone now.
            Task.WaitAny([Finished], TimeSpan.FromSeconds(2));
        };
        window.Closed += (_, _) => Cancel();
    }
}
