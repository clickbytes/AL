using AL.Session.Client;
using AL.Session.Contracts;

namespace AL.Desktop;

internal enum EndResult
{
    Ended,
    /// <summary>A program runs in it, or the host cannot tell, so a terminal that was to end only when idle stays.</summary>
    Busy,
    /// <summary>Another window holds its writer lease.</summary>
    Controlled,
    Gone,
    /// <summary>It is no longer the terminal, or the lease, that the person was asked about.</summary>
    Changed,
    Failed
}

// What closing a pane needs from a connection. These wait for their turn: they are never dropped because it is busy.
internal sealed partial class SessionController
{
    /// <summary>A later answer is no answer: the person is asked instead.</summary>
    internal TimeSpan IdleAnswerLimit { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>Null when the host cannot tell, refused, failed or did not answer in time.</summary>
    internal async Task<bool?> ReadIdleAsync(Guid id)
    {
        var query = QueryAsync();
        // The call is left to finish: cancelling it would end the connection with it.
        return await Task.WhenAny(query, Task.Delay(IdleAnswerLimit)) == query ? await query : null;

        async Task<bool?> QueryAsync()
        {
            bool? idle = null;
            await RunAsync(async token =>
            {
                if (connection is not { } source) return;
                try { idle = await source.ReadIdleAsync(id, token); }
                catch (Exception refusal) when (refusal is SessionProtocolException or InvalidDataException or
                    InvalidOperationException)
                {
                    UiFailureReporter.Record(refusal, "Idle state of a terminal");
                }
            });
            return idle;
        }
    }

    /// <summary>
    /// Whether this client can write to the terminal, taking a lease that nobody holds. It joins the terminal for that.
    /// </summary>
    /// <returns><c>Taken</c> when the lease was free and is this client's only since this call.</returns>
    internal async Task<(bool Held, bool Taken)> HoldAsync(Guid id)
    {
        var result = (Held: false, Taken: false);
        await RunAsync(async token =>
        {
            var info = await Owner.AttachAsync(id, token);
            if (info.CanWrite) result = (true, false);
            else if ((await Owner.ClaimAsync(id, info.Epoch, token)).CanWrite) result = (true, true);
        });
        return result;
    }

    /// <param name="stillSame">Whether the terminal is still as the person saw it, before this client takes its lease.</param>
    internal async Task<EndResult> EndAsync(Guid id, bool onlyIfIdle, Func<SessionInfo, bool>? stillSame = null)
    {
        var result = EndResult.Failed;
        await RunAsync(async token =>
        {
            var owner = Owner;
            var attached = Current?.Id == id;
            var held = false;
            try
            {
                // Attaching again answers with the lease as it is now, not as this window last saw it.
                var info = await owner.AttachAsync(id, token);
                held = info.CanWrite;
                if (stillSame?.Invoke(info) == false) result = EndResult.Changed;
                // Claim takes only a vacant lease. Take would revoke input in another window.
                else if (!info.CanWrite) info = await owner.ClaimAsync(id, info.Epoch, token);
                if (result == EndResult.Changed) { }
                else if (!info.CanWrite) result = EndResult.Controlled;
                else
                {
                    if (onlyIfIdle) await owner.EndIdleAsync(id, info.Epoch, token);
                    else await owner.CloseAsync(id, info.Epoch, token);
                    result = EndResult.Ended;
                }
            }
            catch (InvalidOperationException refusal) when (Refused(refusal.Message) is { } known) { result = known; }
            if (result == EndResult.Ended)
            {
                if (attached && Current?.Id == id) ResetAttachment();
                await ListAsync(token);
                SetMessage("Terminal ended");
            }
            // A lease that was held before stays. One that was taken for this is given back.
            else if (!attached && !held && result != EndResult.Gone) await LeaveAsync(owner, id, token);
        });
        return result;

        static EndResult? Refused(string code) => code switch
        {
            SessionErrorCodes.SessionBusy => EndResult.Busy,
            SessionErrorCodes.Observer or SessionErrorCodes.StaleEpoch => EndResult.Controlled,
            SessionErrorCodes.SessionMissing or SessionErrorCodes.SessionClosed or SessionErrorCodes.SessionExited =>
                EndResult.Gone,
            _ => null
        };
    }

    /// <summary>Leaves the terminal running, so that its writer lease is free. Harmless when this client never joined it.</summary>
    internal Task ReleaseAsync(Guid id) => RunAsync(async token =>
    {
        // Without the host there is nothing to leave, and the window stops showing the terminal all the same.
        if (connection is { } owner) await LeaveAsync(owner, id, token);
        if (Current?.Id == id) ResetAttachment();
    });

    private static async Task LeaveAsync(Connection owner, Guid id, CancellationToken token)
    {
        try { await owner.DetachAsync(id, token); }
        catch (InvalidOperationException gone) when (gone.Message is SessionErrorCodes.NotAttached or
            SessionErrorCodes.SessionMissing or SessionErrorCodes.SessionClosed or SessionErrorCodes.SessionExited) { }
    }
}
