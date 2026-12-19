using Modules;

namespace AL.Runtime.Dispatch;

// A single local subscriber. Completion includes delivery, without a second unbounded queue.
internal sealed class LocalPublisher<T>(ISubscriber<T> target) : IPublisher<T> where T : IEvent
{
    public async Task PublishAsync(T message, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try { await target.OnAsync(message, ct).ConfigureAwait(false); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { throw new ModuleError("timeout"); }
        catch (Exception) { throw new ModuleError("delivery_failed"); }
    }
}
