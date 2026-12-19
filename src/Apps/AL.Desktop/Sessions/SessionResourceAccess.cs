using AL.Session.Contracts;

namespace AL.Desktop;

// Reads and policy changes share the controller's operation gate with attach, input and close.
// Re-read both the owner and the writer after waiting for the gate. The caller can cancel
// queued work or discard a read. Once an exchange starts, cancelling it would tear down the
// shared pipe. Drain the reply under the connection lifetime and Lane's own deadline.
// Return the host's actual acknowledgement for a mutation even if its editor has closed.
internal sealed class SessionResourceAccess(Func<Connection?> connection, Func<SessionTarget?> writerTarget,
    Func<Guid?> selected, Func<bool> busy, SemaphoreSlim operations, CancellationToken lifetime)
{
    public async Task<TerminalDomainsSnapshot> ReadDomainsAsync(CancellationToken ct)
    {
        lifetime.ThrowIfCancellationRequested();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime, ct);
        await operations.WaitAsync(request.Token);
        try
        {
            if (connection() is not { } owner) throw new InvalidOperationException("The session host is unavailable.");
            request.Token.ThrowIfCancellationRequested();
            var snapshot = await owner.ReadDomainsAsync(lifetime);
            request.Token.ThrowIfCancellationRequested();
            return snapshot;
        }
        finally { operations.Release(); }
    }

    public async Task<TerminalDomainsSnapshot> SetDomainLimitAsync(SessionTarget target, string domain, int slots, CancellationToken ct)
    {
        lifetime.ThrowIfCancellationRequested();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime, ct);
        await operations.WaitAsync(request.Token);
        try
        {
            if (writerTarget() != target || connection() is not { } owner)
                throw new InvalidOperationException("Input control changed. Take control before changing domain capacity.");
            request.Token.ThrowIfCancellationRequested();
            return await owner.SetDomainLimitAsync(target.Id, target.Epoch, domain, slots, lifetime);
        }
        finally { operations.Release(); }
    }

    public async Task<TerminalResourceSnapshot> ReadResourcesAsync(Guid id, SessionTarget? writer,
        int? basisPoints, CancellationToken cancellation)
    {
        lifetime.ThrowIfCancellationRequested();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime, cancellation);
        await operations.WaitAsync(request.Token);
        try
        {
            if (selected() != id || connection() is not { } owner)
                throw new InvalidOperationException("The selected session is unavailable.");
            request.Token.ThrowIfCancellationRequested();
            if (basisPoints is null)
            {
                var snapshot = await owner.ReadResourcesAsync(id, lifetime);
                request.Token.ThrowIfCancellationRequested();
                return snapshot;
            }
            if (writer is not { } target || writerTarget() != target)
                throw new InvalidOperationException("Input control changed. Take control to adjust the CPU limit.");
            return await owner.SetCpuLimitAsync(id, target.Epoch, basisPoints.Value, lifetime);
        }
        finally { operations.Release(); }
    }

    internal async Task<SessionHostInventory?> ReadSessionHostInventoryAsync(CancellationToken cancellation)
    {
        lifetime.ThrowIfCancellationRequested();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime, cancellation);
        await operations.WaitAsync(request.Token);
        try
        {
            if (connection() is not { } owner) return null;
            request.Token.ThrowIfCancellationRequested();
            var sessions = await owner.ListAsync(lifetime);
            request.Token.ThrowIfCancellationRequested();
            return connection() == owner ? new(owner.Generation, owner.OwnerProcessId, sessions) : null;
        }
        finally { operations.Release(); }
    }

    internal async Task<TerminalResourceSnapshot> BudgetCpuAsync(Guid generation, Guid id, long epoch,
        int? basisPoints, Func<bool> stillCurrent, CancellationToken cancellation)
    {
        lifetime.ThrowIfCancellationRequested();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime, cancellation);
        await operations.WaitAsync(request.Token);
        try
        {
            if (connection() is not { } owner || owner.Generation != generation || busy() || !stillCurrent())
                throw new InvalidOperationException("The terminal changed. Refresh and review the plan.");
            request.Token.ThrowIfCancellationRequested();
            var session = (await owner.ListAsync(lifetime)).SingleOrDefault(item => item.Id == id);
            request.Token.ThrowIfCancellationRequested();
            if (connection() != owner || session is not { CanWrite: true, Exited: false } ||
                session.Epoch != epoch || busy() || !stillCurrent())
                throw new InvalidOperationException("Writer changed. Refresh and review the plan.");
            request.Token.ThrowIfCancellationRequested();
            if (basisPoints is null)
            {
                var snapshot = await owner.ReadResourcesAsync(id, lifetime);
                request.Token.ThrowIfCancellationRequested();
                return snapshot;
            }
            if (basisPoints is < 1 or > TerminalResourceSnapshot.CpuPolicyMaxBasisPoints)
                throw new ArgumentOutOfRangeException(nameof(basisPoints));
            return await owner.SetCpuLimitAsync(id, epoch, basisPoints.Value, lifetime);
        }
        finally { operations.Release(); }
    }
}
