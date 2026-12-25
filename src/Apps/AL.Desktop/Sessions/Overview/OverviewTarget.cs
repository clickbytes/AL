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
}
