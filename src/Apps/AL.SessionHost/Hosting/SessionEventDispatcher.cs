using System.Threading.Channels;
using AL.Session.Contracts;
using global::Modules;

namespace AL.SessionHost;

internal interface ISessionSubscriber : ISubscriber<SessionEvent>
{
    Task ReplaceAsync(SessionEventSnapshot snapshot, CancellationToken ct);
}

// One dispatcher per subscription. The wake-up channel is independent of the bounded
// payload channel so losing the final payload always schedules a fresh snapshot.
internal sealed class SessionEventDispatcher(SessionEventBuffer source, ISessionSubscriber receiver, int capacity = 256)
    : IPublisher<SessionEvent>, IAsyncDisposable
{
    private readonly Channel<SessionChange> changes = Channel.CreateBounded<SessionChange>(
        new BoundedChannelOptions(capacity) { SingleReader = true, SingleWriter = true });
    private readonly Channel<bool> wake = Channel.CreateBounded<bool>(1);
    private readonly CancellationTokenSource stop = new();
    private Task? worker;
    private SessionEventSnapshot? initial;
    private long dropped, failures, position;
    private int dirty, disposed;

    internal long Dropped => Interlocked.Read(ref dropped);
    internal long Failures => Interlocked.Read(ref failures);
    internal long Position => Interlocked.Read(ref position);

    internal void Start()
    {
        if (worker is not null || disposed != 0) throw new InvalidOperationException("Subscription already used.");
        source.Subscribe(this);
        worker = Task.Run(() => ConsumeAsync(stop.Token));
    }

    internal void Initialize(SessionEventSnapshot snapshot)
    {
        initial = snapshot;
        wake.Writer.TryWrite(true);
    }

    internal void Offer(SessionChange change)
    {
        if (!changes.Writer.TryWrite(change))
        {
            Interlocked.Increment(ref dropped);
            Interlocked.Exchange(ref dirty, 1);
        }
        wake.Writer.TryWrite(true);
    }

    public Task PublishAsync(SessionEvent message, CancellationToken ct) => receiver.OnAsync(message, ct);

    private async Task ConsumeAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var _ in wake.Reader.ReadAllAsync(ct))
            {
                try
                {
                    if (Interlocked.Exchange(ref dirty, 0) != 0) initial = source.Snapshot();
                    if (initial is { } snapshot)
                    {
                        await receiver.ReplaceAsync(snapshot, ct).WaitAsync(ct);
                        Interlocked.Exchange(ref position, snapshot.Position);
                        initial = null;
                    }
                    while (changes.Reader.TryRead(out var item))
                    {
                        ct.ThrowIfCancellationRequested();
                        if (item.Position <= position) continue;
                        if (item.Position != position + 1)
                        {
                            Interlocked.Exchange(ref dirty, 1);
                            wake.Writer.TryWrite(true);
                            break;
                        }
                        await PublishAsync(item.Event, ct).WaitAsync(ct);
                        Interlocked.Exchange(ref position, item.Position);
                    }
                }
                catch (Exception) when (!ct.IsCancellationRequested)
                {
                    Interlocked.Increment(ref failures);
                    Interlocked.Exchange(ref dirty, 1);
                    await Task.Delay(50, ct);
                    wake.Writer.TryWrite(true);
                }
            }
            // Completion can race a failed OnAsync after the final wake-up.
            if (Volatile.Read(ref dirty) != 0 || initial is not null)
            {
                var final = source.Snapshot();
                await receiver.ReplaceAsync(final, ct).WaitAsync(ct);
                Interlocked.Exchange(ref position, final.Position);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception) { Interlocked.Increment(ref failures); }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        source.Unsubscribe(this);
        wake.Writer.TryComplete();
        if (worker is null) { stop.Dispose(); return; }
        if (await Task.WhenAny(worker, Task.Delay(1000)) == worker)
        {
            await worker;
            stop.Dispose();
            return;
        }
        // Never join an untrusted cancellation callback on the host shutdown path.
        _ = Task.WhenAll(worker, stop.CancelAsync()).ContinueWith(done =>
        {
            if (done.Exception is not null) Interlocked.Increment(ref failures);
            stop.Dispose();
        }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }
}
