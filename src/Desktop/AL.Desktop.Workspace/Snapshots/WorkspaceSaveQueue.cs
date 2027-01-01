namespace AL.Desktop;

// Preserve capture order across windows. Failed writes surface to their own caller only.
internal sealed class WorkspaceSaveQueue
{
    private readonly Dictionary<Guid, Task> tails = [];

    private readonly Dictionary<Guid, Batch> batches = [];

    private sealed class Batch(Action write)
    {
        internal Action Write = write;
        internal readonly TaskCompletionSource Flush = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal Task Completion = Task.CompletedTask;
    }

    // Replace a pending checkpoint without resetting its deadline. All of its windows
    // await the same result. A named or closing save always establishes a new boundary.
    public Task Enqueue(Guid workspaceId, Action write, bool checkpoint = false)
    {
        lock (tails)
        {
            if (checkpoint && batches.TryGetValue(workspaceId, out var waiting))
            {
                waiting.Write = write;
                return waiting.Completion;
            }
            Flush(workspaceId);
            var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var previous = tails.GetValueOrDefault(workspaceId, Task.CompletedTask);
            tails[workspaceId] = finished.Task;
            var batch = new Batch(write);
            if (checkpoint) batches.Add(workspaceId, batch);
            return batch.Completion = WriteAsync(workspaceId, batch, checkpoint, previous, finished);
        }
    }

    internal void Flush(Guid workspaceId)
    {
        lock (tails)
            if (batches.Remove(workspaceId, out var batch)) batch.Flush.TrySetResult();
    }

    private async Task WriteAsync(Guid workspaceId, Batch batch, bool checkpoint, Task previous, TaskCompletionSource finished)
    {
        try
        {
            if (checkpoint)
            {
                await Task.WhenAny(batch.Flush.Task, Task.Delay(TimeSpan.FromSeconds(2))).ConfigureAwait(false);
                lock (tails)
                    if (batches.GetValueOrDefault(workspaceId) == batch) batches.Remove(workspaceId);
            }
            await previous.ConfigureAwait(false);
            await Task.Run(batch.Write).ConfigureAwait(false);
        }
        finally
        {
            lock (tails)
            {
                if (tails[workspaceId] == finished.Task) tails.Remove(workspaceId);
                finished.SetResult();
            }
        }
    }
}
