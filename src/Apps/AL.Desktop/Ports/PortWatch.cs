using System.ComponentModel;

namespace AL.Desktop;

/// <summary>Follows one local TCP port until its listener changes, and says so. A window follows at most one.</summary>
/// <param name="read">Reads the listeners. It runs in the background.</param>
/// <param name="show">Shows the port again, from the notice.</param>
/// <param name="interval">The time between two readings. Null for two seconds.</param>
internal sealed class PortWatch(INotices notices, Func<LocalListener[]> read, Func<int, Task> show,
    TimeSpan? interval = null) : IDisposable
{
    private readonly TimeSpan interval = interval ?? TimeSpan.FromSeconds(2);
    private CancellationTokenSource? current;
    private int revision;

    internal event Action? Changed;

    /// <summary>The port that is followed, or null.</summary>
    internal int? Port { get; private set; }

    /// <param name="original">The listener that has to change. Null waits for the port to open.</param>
    internal void Start(int port, LocalListener? original)
    {
        Stop();
        var watch = current = new();
        Port = port;
        notices.Post($"Watching TCP port {port}.", NoticeSeverity.Information, new NoticeAction("Stop", () =>
        {
            if (watch == current) Stop();
            return Task.CompletedTask;
        }));
        Changed?.Invoke();
        _ = FollowAsync(port, original, watch);
    }

    internal void Stop()
    {
        // Also retire an action left in notice history after this watch completed.
        revision++;
        if (current is not { } watch) return;
        (current, Port) = (null, null);
        watch.Cancel();
        Changed?.Invoke();
    }

    public void Dispose()
    {
        Changed = null;
        Stop();
    }

    private async Task FollowAsync(int port, LocalListener? original, CancellationTokenSource watch)
    {
        var token = watch.Token;
        try
        {
            while (true)
            {
                await Task.Delay(interval, token);
                var listeners = await Task.Run(read, token);
                if (token.IsCancellationRequested) return;
                if (original is null ? listeners.All(row => row.Port != port) : listeners.Contains(original)) continue;
                Stop();
                var completed = revision;
                notices.Post($"TCP port {port} changed.", NoticeSeverity.Information,
                    new NoticeAction("Show port", () => completed == revision ? show(port) : Task.CompletedTask));
                return;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception failure) when (failure is Win32Exception or IOException)
        {
            if (token.IsCancellationRequested) return;
            Stop();
            notices.Refuse(failure.Message);
        }
        finally { watch.Dispose(); }
    }
}
