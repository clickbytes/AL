using System.Threading.Channels;

namespace AL.Memory;

/// <summary>Serializes SQLite work off the UI thread. The queue applies backpressure instead of losing records.</summary>
public sealed class ActivityStore : IActivityStore
{
    private const int BatchSize = 128;
    private static readonly TimeSpan FlushDelay = TimeSpan.FromMilliseconds(25);
    private static readonly TimeSpan SearchIdle = TimeSpan.FromMinutes(2);
    private readonly Channel<Request> queue = Channel.CreateBounded<Request>(new BoundedChannelOptions(32)
    {
        SingleReader = true,
        FullMode = BoundedChannelFullMode.Wait
    });
    private readonly Task worker;

    public ActivityStore(string path) : this(path, TimeProvider.System) { }

    internal ActivityStore(string path, TimeProvider clock)
    {
        var location = Path.GetFullPath(path);
        worker = Task.Run(() => ProcessAsync(location, clock));
    }

    public Task SetScopeAsync(IReadOnlyList<Guid> projects, int retentionDays, CancellationToken token)
    {
        if (retentionDays is < 1 or > 36500) throw new ArgumentOutOfRangeException(nameof(retentionDays));
        var selection = projects.ToHashSet();
        if (selection.Contains(Guid.Empty)) throw new ArgumentException("Expected a project ID.", nameof(projects));
        return SendAsync(new(token, db => { db.SetScope(selection, retentionDays, token); return null; }));
    }

    public Task ForgetAsync(IReadOnlyCollection<Guid> projects, CancellationToken token)
    {
        var selection = projects.Distinct().ToArray();
        return SendAsync(new(token, db => { db.Forget(selection, token); return null; }));
    }

    public Task SetSourcesAsync(IReadOnlyList<ActivitySource> sources, CancellationToken token)
    {
        var selection = sources.Distinct().ToArray();
        if (selection.Any(s => s.ProjectId == Guid.Empty || s.Kind is not ("git" or "ci") || string.IsNullOrWhiteSpace(s.Root)))
            throw new ArgumentException("Expected a project and a trusted Git or CI source.", nameof(sources));
        return SendAsync(new(token, db => { db.SetSources(selection, token); return null; }));
    }

    public async Task AppendAsync(IReadOnlyList<ActivityItem> items, CancellationToken token)
    {
        for (var start = 0; start < items.Count; start += BatchSize)
        {
            token.ThrowIfCancellationRequested();
            var chunk = new ActivityItem[Math.Min(BatchSize, items.Count - start)];
            for (var i = 0; i < chunk.Length; i++)
            {
                var item = items[start + i];
                if (item.ProjectId == Guid.Empty || string.IsNullOrWhiteSpace(item.Key) ||
                    string.IsNullOrWhiteSpace(item.Kind) || string.IsNullOrWhiteSpace(item.Title) ||
                    (long)item.Key.Length + item.Kind.Length + item.Title.Length + item.Detail.Length +
                    item.Worktree.Length + item.Operation.Length + item.State.Length + item.Target.Length > 128 * 1024)
                    throw new ArgumentException("Invalid or oversized activity.", nameof(items));
                chunk[i] = item;
            }
            if (chunk.Any(item => item.Kind == "decision"))
                await SendAsync(new(token, db => { db.Append(chunk); return null; })).ConfigureAwait(false);
            else
                await SendAsync(new(token, null, chunk)).ConfigureAwait(false);
        }
    }

    public async Task<ActivityPage> QueryAsync(ActivityQuery query, CancellationToken token)
    {
        if (query.Limit is < 1 or > 4096 || query.From > query.To || query.Search.Length > 1024 ||
            query.Balanced && query.Cursor is not null)
            throw new ArgumentException("Invalid activity range, search or page.", nameof(query));
        var frozen = query with { Projects = query.Projects.Distinct().ToArray() };
        return (await SendAsync(new(token, db => db.Query(frozen, token))).ConfigureAwait(false))!;
    }

    public async Task<ActivityItem?> FindAsync(Guid projectId, string key, CancellationToken token)
    {
        var result = await SendAsync(new(token, db => db.Find(projectId, key))).ConfigureAwait(false);
        return result?.Items.SingleOrDefault();
    }

    public Task DeleteAsync(Guid projectId, string key, CancellationToken token) =>
        SendAsync(new(token, db => { db.Delete(projectId, key); return null; }));

    public Task DeleteRunsAsync(IReadOnlyCollection<Guid> runs, CancellationToken token)
    {
        var ids = runs.Distinct().ToArray();
        return SendAsync(new(token, db => { db.DeleteRuns(ids, token); return null; }));
    }

    public async Task<IReadOnlyList<ActivityItem>> FailuresAsync(IReadOnlyList<Guid> projects,
        DateTimeOffset from, DateTimeOffset to, CancellationToken token, bool unread = false)
    {
        var selection = projects.Distinct().ToArray();
        return (await SendAsync(new(token, db => db.Failures(selection, from, to, unread, token))).ConfigureAwait(false))!.Items;
    }

    public Task ClearSearchAsync(CancellationToken token) =>
        SendAsync(new(token, db => { db.ClearSearch(); return null; }));

    public Task MarkReadAsync(Guid projectId, long through, CancellationToken token) =>
        SendAsync(new(token, db => { db.MarkRead(projectId, through); return null; }));

    private sealed record Request(CancellationToken Token, Func<ActivityDatabase, ActivityPage?>? Run,
        ActivityItem[]? Items = null)
    {
        internal TaskCompletionSource<ActivityPage?> Completed { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private async Task<ActivityPage?> SendAsync(Request request)
    {
        request.Token.ThrowIfCancellationRequested();
        try { await queue.Writer.WriteAsync(request, request.Token).ConfigureAwait(false); }
        catch (ChannelClosedException) { throw new ObjectDisposedException(nameof(ActivityStore)); }
        return await request.Completed.Task.ConfigureAwait(false);
    }

    private async Task ProcessAsync(string location, TimeProvider clock)
    {
        ActivityDatabase? database = null;
        try
        {
            while (await WaitForWorkAsync(database).ConfigureAwait(false))
            {
                if (!queue.Reader.TryRead(out var request)) continue;
                if (request.Token.IsCancellationRequested)
                {
                    request.Completed.TrySetCanceled(request.Token);
                    continue;
                }
                try
                {
                    database ??= new ActivityDatabase(location, clock);
                    if (request.Items is not null)
                        await FlushAsync(database, request).ConfigureAwait(false);
                    else
                        request.Completed.TrySetResult(request.Run!(database));
                }
                catch (OperationCanceledException) when (request.Token.IsCancellationRequested)
                {
                    request.Completed.TrySetCanceled(request.Token);
                }
                catch (Exception failure) { request.Completed.TrySetException(failure); }
            }
        }
        catch (Exception failure)
        {
            queue.Writer.TryComplete(failure);
            while (queue.Reader.TryRead(out var pending)) pending.Completed.TrySetException(failure);
            throw;
        }
        finally { database?.Dispose(); }
    }

    private async ValueTask<bool> WaitForWorkAsync(ActivityDatabase? database)
    {
        // Never keep an inactive private search index around for the lifetime of the app.
        // In the usual non-search case there is no timer and no periodic wakeup.
        if (database is { HasIndex: true })
        {
            var remaining = SearchIdle - database.SearchAge;
            if (remaining > TimeSpan.Zero)
            {
                if (queue.Reader.TryPeek(out _)) return true;
                using var expiry = new CancellationTokenSource(remaining);
                try { return await queue.Reader.WaitToReadAsync(expiry.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (expiry.IsCancellationRequested) { }
            }
            database.ClearSearch();
        }
        return await queue.Reader.WaitToReadAsync().ConfigureAwait(false);
    }

    private async Task FlushAsync(ActivityDatabase database, Request first)
    {
        var batch = new List<Request> { first };
        var count = first.Items!.Length;
        if (count < BatchSize)
        {
            using var timeout = new CancellationTokenSource(FlushDelay);
            try
            {
                while (count < BatchSize && await queue.Reader.WaitToReadAsync(timeout.Token).ConfigureAwait(false))
                {
                    if (!queue.Reader.TryPeek(out var next) || next.Items is null ||
                        next.Items.Length + count > BatchSize || !queue.Reader.TryRead(out next)) break;
                    batch.Add(next);
                    count += next.Items!.Length;
                }
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested) { }
        }
        try
        {
            foreach (var request in batch)
                if (request.Token.IsCancellationRequested) request.Completed.TrySetCanceled(request.Token);
            database.Append(batch.Where(r => !r.Completed.Task.IsCanceled).SelectMany(r => r.Items!));
            foreach (var request in batch) request.Completed.TrySetResult(null);
        }
        catch (Exception failure)
        {
            foreach (var request in batch) request.Completed.TrySetException(failure);
        }
    }

    public async ValueTask DisposeAsync()
    {
        queue.Writer.TryComplete();
        await worker.ConfigureAwait(false);
    }
}
