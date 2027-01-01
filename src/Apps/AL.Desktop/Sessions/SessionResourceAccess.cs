using AL.Session.Contracts;

namespace AL.Desktop;

// The UI may stop waiting immediately. Keep the controller gate and the connection lifetime
// until the outstanding exchange is drained (or Lane retires a broken pipe).
internal sealed class SessionResourceAccess(Func<Connection?> connection, Func<SessionTarget?> writerTarget,
    Func<Guid?> selected, Func<bool> busy, SemaphoreSlim operations, CancellationToken lifetime,
    Func<Exception, Task> lost)
{
    private readonly CpuLimitWrites writes = new();

    public Task<TerminalDomainsSnapshot> ReadDomainsAsync(CancellationToken ct) =>
        RunAsync(ct, (owner, _) => owner.ReadDomainsAsync(lifetime));

    public Task<TerminalDomainsSnapshot> SetDomainLimitAsync(SessionTarget target, string domain, int slots, CancellationToken ct) =>
        RunAsync(ct, (owner, _) =>
        {
            if (writerTarget() != target)
                throw new InvalidOperationException("Input control changed. Take control before changing group limits.");
            return owner.SetDomainLimitAsync(target.Id, target.Epoch, domain, slots, lifetime);
        });

    public Task<TerminalResourceSnapshot> ReadResourcesAsync(Guid id, SessionTarget? writer,
        CpuWrite? write, CancellationToken cancellation) =>
        RunAsync(cancellation, async (owner, request) =>
        {
            if (selected() != id) throw new InvalidOperationException("The selected terminal is unavailable.");
            TerminalResourceSnapshot snapshot;
            if (write is { } wanted)
            {
                var target = SessionCpuLimit.RequireWriter(writer, writerTarget());
                if (target.Id != id) throw new InvalidOperationException("The selected terminal changed.");
                var current = await owner.ReadResourcesAsync(id, lifetime);
                SessionCpuLimit.Confirmed(current);
                request.ThrowIfCancellationRequested();
                if (connection() != owner || selected() != id || writerTarget() != target)
                    throw new InvalidOperationException("The selected terminal changed.");
                snapshot = await writes.ApplyAsync(id, wanted.BasisPoints, () => owner.SetLimitsAsync(id, target.Epoch,
                    current.RequestedLimits with { CpuBasisPoints = wanted.BasisPoints }, lifetime));
            }
            else snapshot = await owner.ReadResourcesAsync(id, lifetime);
            if (selected() != id || (writer is not null && writerTarget() != writer))
                throw new InvalidOperationException("The selected terminal changed.");
            return snapshot;
        });

    public Task<TerminalResourceSnapshot> ApplyLimitsAsync(SessionTarget writer, TerminalJobLimits limits,
        CancellationToken cancellation) =>
        RunAsync(cancellation, async (owner, _) =>
        {
            void RequireSelected()
            {
                if (selected() != writer.Id || writerTarget() != writer)
                    throw new InvalidOperationException("The selected terminal changed.");
            }

            RequireSelected();
            var snapshot = await writes.ApplyLimitsAsync(writer.Id, limits,
                () => owner.SetLimitsAsync(writer.Id, writer.Epoch, limits, lifetime));
            RequireSelected();
            return snapshot;
        });

    // Reading changes nothing, so it needs neither the selection nor the input control.
    internal Task<TerminalResourceSnapshot> SampleAsync(Guid id, CancellationToken cancellation) =>
        RunAsync(cancellation, (owner, _) => owner.ReadResourcesAsync(id, lifetime));

    internal Task<SessionHostInventory?> ReadSessionHostInventoryAsync(CancellationToken cancellation)
    {
        if (connection() is null) return Task.FromResult<SessionHostInventory?>(null);
        return RunAsync<SessionHostInventory?>(cancellation, async (owner, _) =>
        {
            var sessions = await owner.ListAsync(lifetime);
            writes.Retain(sessions);
            return new SessionHostInventory(owner.Generation, owner.OwnerProcessId, sessions);
        });
    }

    internal Task<TerminalResourceSnapshot> BudgetCpuAsync(Guid generation, Guid id, long epoch,
        CpuWrite? write, Func<bool> stillCurrent, CancellationToken cancellation, CpuBudgetChange? change = null) =>
        RunAsync(cancellation, async (owner, request) =>
        {
            void RequireCurrent()
            {
                request.ThrowIfCancellationRequested();
                if (connection() != owner || owner.Generation != generation || busy() || !stillCurrent())
                    throw new InvalidOperationException("The terminal changed. Refresh and review the plan.");
            }

            RequireCurrent();
            var sessions = await owner.ListAsync(lifetime);
            RequireCurrent();
            writes.Retain(sessions);
            var session = sessions.SingleOrDefault(item => item.Id == id);
            if (session is null || !SessionCpuLimit.IsWriter(session, id, epoch) ||
                (change is not null && !change.Matches(owner.OwnerProcessId, session)))
                throw new InvalidOperationException("Terminal control or process changed. Refresh and review the plan.");

            var snapshot = await owner.ReadResourcesAsync(id, lifetime);
            RequireCurrent();
            if (write is not { } wanted)
            {
                change?.Capture(snapshot, writes.Revision(id));
                return snapshot;
            }

            // Compare and send under the same controller gate. The host checks membership and
            // writer epoch again, so a takeover between these two exchanges cannot authorize a write.
            if (change is null || change.Allocation.Terminal.SessionId != id ||
                change.Allocation.Terminal.OwnerGeneration != generation)
                throw new InvalidOperationException("A verified budget is required.");
            change.Check(snapshot, writes.Revision(id));
            return await writes.ApplyAsync(id, wanted.BasisPoints,
                () => owner.SetLimitsAsync(id, epoch,
                    snapshot.RequestedLimits with { CpuBasisPoints = wanted.BasisPoints }, lifetime), change);
        });

    private Task<T> RunAsync<T>(CancellationToken cancellation, Func<Connection, CancellationToken, Task<T>> action)
    {
        var owner = connection();
        return WaitForViewAsync(ExchangeAsync(), cancellation);

        async Task<T> ExchangeAsync()
        {
            using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime, cancellation);
            await operations.WaitAsync(request.Token);
            try
            {
                request.Token.ThrowIfCancellationRequested();
                if (owner is null || connection() != owner)
                    throw new InvalidOperationException("The session host is unavailable.");
                var result = await action(owner, request.Token);
                request.Token.ThrowIfCancellationRequested();
                if (connection() != owner) throw new InvalidOperationException("Session host changed.");
                return result;
            }
            catch (Exception failure) when (SessionCallFailure.Classify(failure, lifetime, cancellation) == SessionCallFailureKind.ConnectionLost)
            {
                await lost(failure);
                throw;
            }
            finally { operations.Release(); }
        }
    }

    internal static async Task<T> WaitForViewAsync<T>(Task<T> exchange, CancellationToken cancellation)
    {
        try { return await exchange.WaitAsync(cancellation); }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // Observe a failure even if the caller left while the pipe was draining.
            _ = exchange.ContinueWith(task => { _ = task.Exception; }, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            throw;
        }
    }
}
