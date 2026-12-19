namespace AL.Desktop;

// One in-flight sample per window. Cancellation is advisory, identity decides whether to publish.
internal sealed class ResourceSampleCoordinator(Action<ResourceViewState> publish)
{
    private CancellationTokenSource? active;
    private ResourceViewState? current;

    internal void Clear()
    {
        current = null;
        var pending = active;
        active = null;
        pending?.Cancel();
    }

    internal Task SelectAsync(ResourceViewState next, Func<CancellationToken, Task<ResourceViewState>> read,
        bool force = false)
    {
        if (!force && current?.Target == next.Target) return Task.CompletedTask;
        Clear();
        current = next;
        return LoadAsync(read);
    }

    internal async Task LoadAsync(Func<CancellationToken, Task<ResourceViewState>> read)
    {
        if (current is not { } state || active is not null) return;
        using var request = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        active = request;
        publish(state with { Busy = true, Message = null });
        ResourceViewState result;
        try
        {
            result = await read(request.Token);
        }
        catch (OperationCanceledException)
        {
            result = Failed("Resource request cancelled or timed out.");
        }
        catch (Exception failure) when (failure is IOException or InvalidOperationException or ArgumentException)
        {
            result = Failed(failure.Message);
        }
        if (active != request || current?.Target != state.Target) return;
        active = null;
        current = result with { Busy = false };
        publish(current);

        ResourceViewState Failed(string message) => state with { Resources = null, Domains = null, Message = message };
    }
}
