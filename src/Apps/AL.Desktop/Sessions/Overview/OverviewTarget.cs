using AL.Session.Contracts;

namespace AL.Desktop;

// Actions are bound to a specific process, even if a refreshed list reuses its row.
internal sealed record OverviewTarget(Guid Generation, SessionInfo Session)
{
    internal bool Matches(Guid generation, SessionInfo? current) =>
        generation != Guid.Empty && generation == Generation && !Session.Exited &&
        current is { Exited: false } && current.Id == Session.Id &&
        current.ProcessId == Session.ProcessId && current.StartedUtcTicks == Session.StartedUtcTicks;

    private async Task<SessionInfo> ObserveAsync(Connection peer, CancellationToken ct)
    {
        if (peer.Generation != Generation) throw new InvalidOperationException(SessionErrorCodes.HostChanged);
        var observed = await peer.AttachAsync(Session.Id, ct);
        if (!Matches(peer.Generation, observed)) throw new InvalidOperationException(SessionErrorCodes.SessionMissing);
        return observed;
    }

    internal async Task<TerminalFrame> SnapshotAsync(CancellationToken ct)
    {
        await using var peer = await Connection.OpenAsync(ct);
        await ObserveAsync(peer, ct);
        var view = await peer.ReadAsync(Session.Id, -1, ct);
        if (!Matches(peer.Generation, view.Session) || view.Frame is null)
            throw new InvalidOperationException(SessionErrorCodes.SessionMissing);
        return view.Frame;
    }

    internal async Task EndDetachedAsync(Func<bool> stillCurrent, CancellationToken ct)
    {
        await using var peer = await Connection.OpenAsync(ct);
        var observed = await ObserveAsync(peer, ct);
        if (observed.Epoch != Session.Epoch || !stillCurrent()) throw new InvalidOperationException(SessionErrorCodes.StaleEpoch);
        // Claim only a vacant lease. Take would revoke input in another window.
        var claimed = await peer.ClaimAsync(Session.Id, observed.Epoch, ct);
        if (!claimed.CanWrite) throw new InvalidOperationException(SessionErrorCodes.Observer);
        if (!Matches(peer.Generation, claimed) || !stillCurrent()) throw new InvalidOperationException(SessionErrorCodes.StaleEpoch);
        await peer.CloseAsync(Session.Id, claimed.Epoch, ct);
    }
}
