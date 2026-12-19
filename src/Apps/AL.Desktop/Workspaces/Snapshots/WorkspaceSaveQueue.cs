namespace AL.Desktop;

// Preserve capture order across windows. Failed writes surface to their own caller only.
internal sealed class WorkspaceSaveQueue
{
    private readonly Dictionary<Guid, Task> tails = [];

    public async Task Enqueue(Guid workspaceId, Action write)
    {
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task previous;
        lock (tails)
        {
            previous = tails.GetValueOrDefault(workspaceId, Task.CompletedTask);
            tails[workspaceId] = finished.Task;
        }
        try
        {
            await previous.ConfigureAwait(false);
            await Task.Run(write).ConfigureAwait(false);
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
