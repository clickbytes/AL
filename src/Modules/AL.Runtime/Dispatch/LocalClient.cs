using System.Threading.Channels;
using Modules;

namespace AL.Runtime.Dispatch;

// One reader per handler. Capacity counts requests waiting behind the active call.
internal sealed class LocalClient<TQuery, TResult> : IClient<TQuery, TResult>, IAsyncDisposable
    where TQuery : IRequest<TResult>
{
    private sealed class Work(TQuery request, CancellationToken token)
    {
        internal readonly TQuery Request = request;
        internal readonly CancellationToken Token = token;
        internal readonly TaskCompletionSource<TResult> Result =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private CancellationTokenRegistration registration;

        internal void WatchCancellation() =>
            registration = Token.Register(static state =>
            {
                var item = (Work)state!;
                item.Result.TrySetCanceled(item.Token);
            }, this);

        internal void StopWatching() => registration.Dispose();
    }

    private readonly Channel<Work> mailbox;
    private readonly Task drain;
    private int outstanding;
    internal int Outstanding => Volatile.Read(ref outstanding);

    internal LocalClient(IHandler<TQuery,TResult> handler, int capacity)
    {
        ArgumentNullException.ThrowIfNull(handler);
        mailbox = Channel.CreateBounded<Work>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            AllowSynchronousContinuations = false
        });
        drain = DispatchAsync(handler);
    }

    public Task<TResult> SendAsync(TQuery request, CancellationToken ct)
    {
        if (ct.IsCancellationRequested) return Task.FromCanceled<TResult>(ct);
        var work = new Work(request, ct);
        work.WatchCancellation();
        Interlocked.Increment(ref outstanding);
        if (mailbox.Writer.TryWrite(work)) return work.Result.Task;
        Interlocked.Decrement(ref outstanding);
        work.StopWatching();
        return Task.FromException<TResult>(new ModuleError("not_admitted"));
    }

    // Bound writers waiting outside the mailbox as well as work inside it. The
    // active handler still owns its slot after a caller timeout or disconnect.
    internal async Task<TResult> SendWhenReadyAsync(TQuery request, int limit, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var item = new Work(request, ct);
        int count;
        do
        {
            count = Outstanding;
            if (count >= limit) throw new ModuleError("not_admitted");
        } while (Interlocked.CompareExchange(ref outstanding, count + 1, count) != count);
        try
        {
            item.WatchCancellation();
            await mailbox.Writer.WriteAsync(item, ct).ConfigureAwait(false);
        }
        catch (ChannelClosedException)
        {
            Interlocked.Decrement(ref outstanding);
            item.StopWatching();
            throw new ModuleError("not_admitted");
        }
        catch
        {
            Interlocked.Decrement(ref outstanding);
            item.StopWatching();
            throw;
        }
        return await item.Result.Task.ConfigureAwait(false);
    }

    private async Task DispatchAsync(IHandler<TQuery,TResult> handler)
    {
        await foreach (var work in mailbox.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            // Cancellation frees the caller immediately. The bounded slot stays occupied
            // until the single reader gets here. An active handler owns its cancellation.
            work.StopWatching();
            try
            {
                TResult result;
                try
                {
                    work.Token.ThrowIfCancellationRequested();
                    result = await handler.HandleAsync(work.Request, work.Token).ConfigureAwait(false);
                }
                finally { Interlocked.Decrement(ref outstanding); }
                work.Result.TrySetResult(result);
            }
            catch (OperationCanceledException) when (work.Token.IsCancellationRequested)
            {
                work.Result.TrySetCanceled(work.Token);
            }
            catch (Exception ex) { work.Result.TrySetException(ex); }
        }
    }

    public async ValueTask DisposeAsync()
    {
        mailbox.Writer.TryComplete();
        await drain.ConfigureAwait(false);
    }
}
