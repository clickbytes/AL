namespace AL.Desktop;

/// <summary>Ends the parts of a window in the reverse of the order in which they were handed over.</summary>
internal sealed class PartOwner : IAsyncDisposable
{
    private readonly Stack<object> owned = [];

    /// <summary>Takes a part that holds a timer, a subscription or a process.</summary>
    internal T Own<T>(T part) where T : class
    {
        if (part is not (IDisposable or IAsyncDisposable))
            throw new ArgumentException($"{typeof(T).Name} has nothing to end.", nameof(part));
        owned.Push(part);
        return part;
    }

    /// <summary>A part that fails to end does not keep the others. The first failure is thrown at the end.</summary>
    public async ValueTask DisposeAsync()
    {
        Exception? first = null;
        while (owned.TryPop(out var part))
            try
            {
                if (part is IAsyncDisposable slow) await slow.DisposeAsync();
                else ((IDisposable)part).Dispose();
            }
            catch (Exception failure) when (failure is not OutOfMemoryException) { first ??= failure; }
        if (first is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(first);
    }
}
