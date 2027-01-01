using AL.Session.Client;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>
/// What happens when the host stops answering: forget what it said, connect once more and take the terminal back.
/// The caller holds the operation gate.
/// </summary>
internal sealed class SessionReconnection(SessionConnection host, AttachmentState state, SessionAttachment attachment,
    SessionInventory inventory, CancellationToken lifetime, Action changed, Action<string> setMessage,
    SessionReport report, SessionReport tell, Action<long, long> watchRelease)
{
    internal bool Reconnecting { get; private set; }

    internal async Task LostAsync(Exception exception)
    {
        var previous = state.Current;
        var generation = host.Generation;
        inventory.StopPolling();
        var lost = host.Disconnect();
        inventory.Clear();
        attachment.Reset();
        UiFailureReporter.Record(exception, "Session connection", "The session channel stopped responding.");
        setMessage("Connection ended");
        if (lost is null)
        {
            tell("Connection ended. Use Reconnect to try again.", NoticeSeverity.Failure);
            return;
        }
        try { await lost.DisposeAsync(); }
        catch (Exception failure) { UiFailureReporter.Record(failure, "Session connection cleanup"); }
        if (lifetime.IsCancellationRequested) return;
        try
        {
            Reconnecting = true;
            changed();
            await inventory.ConnectAsync(lifetime);
            if (previous is { Exited: false } && generation != Guid.Empty && host.Generation == generation)
                await ReattachAsync(previous, lifetime);
            report("Reconnected to the session host", NoticeSeverity.Success);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception failure)
        {
            UiFailureReporter.Record(failure, "Session reconnect");
            report(failure is SessionProtocolException refusal
                ? SessionFailure.DescribeProtocol(refusal.Code)
                : "Connection ended. Use Reconnect to try again.", NoticeSeverity.Failure);
        }
        finally
        {
            Reconnecting = false;
            changed();
        }
    }

    // Never replay the operation that lost its connection.
    private async Task ReattachAsync(SessionInfo previous, CancellationToken token)
    {
        if (!inventory.Sessions.Any(SameProcess)) return;
        var owner = host.Owner;
        await TerminalEndQuery.UnlessEndedAsync(owner, previous.Id, async () =>
        {
            var attached = await owner.AttachAsync(previous.Id, token);
            if (!SameProcess(attached)) return;
            attachment.Attach(attached);
            if (!previous.CanWrite || attached.CanWrite) return;
            var revision = attachment.Activation;
            var view = await SessionControl.RequestAsync(owner, attached, onlyIfFree: true, token);
            if (token.IsCancellationRequested || attachment.Activation != revision || owner != host.Current) return;
            if (view is not null && state.Apply(view)) changed();
            if (state.Current is { CanWrite: false, Exited: false })
                watchRelease(revision, attached.Epoch);
        }, token);

        bool SameProcess(SessionInfo live) => !live.Exited && live.Id == previous.Id &&
            live.ProcessId == previous.ProcessId && live.StartedUtcTicks == previous.StartedUtcTicks;
    }
}
