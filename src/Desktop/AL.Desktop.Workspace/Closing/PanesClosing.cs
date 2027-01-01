namespace AL.Desktop;

/// <summary>
/// The panes whose terminals are being ended. Ending a terminal also reports its exit, and the exit of such a pane
/// waits for the close, so that a pane is closed once.
/// </summary>
internal sealed class PanesClosing
{
    private readonly Dictionary<Guid, Task> running = [];

    /// <summary>Holds the exit of these panes until the result is disposed.</summary>
    internal IDisposable Begin(IEnumerable<Guid> panes)
    {
        var ids = panes.ToArray();
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        foreach (var id in ids) running[id] = done.Task;
        return new Ending(() =>
        {
            foreach (var id in ids) running.Remove(id);
            done.TrySetResult();
        });
    }

    /// <summary>Completed when no close of this pane is under way.</summary>
    internal Task Finished(Guid pane) => running.GetValueOrDefault(pane) ?? Task.CompletedTask;

    private sealed class Ending(Action end) : IDisposable
    {
        public void Dispose() => end();
    }
}
