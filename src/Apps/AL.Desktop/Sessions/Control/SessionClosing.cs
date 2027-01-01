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

/// <summary>
/// What ends or leaves a terminal: closing it or its pane, the lease that this takes, and a program that has ended.
/// Apart from the close of the shown terminal, these wait for their turn: they are never dropped because the
/// connection is busy.
/// </summary>
internal sealed class SessionClosing(SessionConnection host, AttachmentState state, SessionAttachment attachment,
    SessionInventory inventory, SessionCommands commands, Action<string> setMessage, Action<EndedTerminal> ended)
{
    internal Task CloseAsync(Guid id, long epoch) => commands.CommandAsync(async token =>
    {
        if (state.Current is { CanWrite: true, Exited: false } session && session.Id == id && session.Epoch == epoch)
        {
            await host.Owner.CloseAsync(id, epoch, token);
            attachment.Reset();
            await inventory.ListAsync(token);
            setMessage("Terminal ended");
        }
    });

    /// <summary>
    /// Whether this client can write to the terminal, taking a lease that nobody holds. It joins the terminal for that.
    /// </summary>
    /// <returns><c>Taken</c> when the lease was free and is this client's only since this call.</returns>
    internal async Task<(bool Held, bool Taken)> HoldAsync(Guid id)
    {
        var result = (Held: false, Taken: false);
        await commands.RunAsync(async token =>
        {
            var info = await host.Owner.AttachAsync(id, token);
            if (info.CanWrite) result = (true, false);
            else if ((await host.Owner.ClaimAsync(id, info.Epoch, token)).CanWrite) result = (true, true);
        });
        return result;
    }

    /// <param name="stillSame">Whether the terminal is still as the person saw it, before this client takes its lease.</param>
    internal async Task<EndResult> EndAsync(Guid id, bool onlyIfIdle, Func<SessionInfo, bool>? stillSame = null)
    {
        var result = EndResult.Failed;
        await commands.RunAsync(async token =>
        {
            var owner = host.Owner;
            var attached = state.Current?.Id == id;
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
                if (attached && state.Current?.Id == id) attachment.Reset();
                await inventory.ListAsync(token);
                setMessage("Terminal ended");
            }
            // A lease that was held before stays. One that was taken for this is given back.
            else if (!attached && !held && result != EndResult.Gone)
                await SessionAttachment.LeaveAsync(owner, id, token);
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
    internal Task ReleaseAsync(Guid id) => commands.RunAsync(async token =>
    {
        // Without the host there is nothing to leave, and the window stops showing the terminal all the same.
        if (host.Current is { } owner) await SessionAttachment.LeaveAsync(owner, id, token);
        if (state.Current?.Id == id) attachment.Reset();
    });

    /// <summary>The attached terminal has ended.</summary>
    // Waits for its turn, so that a launch or a close that is under way finishes first.
    internal Task OnEndedAsync(Guid id) => commands.RunAsync(async token =>
    {
        if (state.Current is not { } session || session.Id != id) return;
        var owner = host.Owner;
        var seen = state.Frame;
        var end = await TerminalEndQuery.ReadAsync(owner, id, token);
        if (host.Current != owner || state.Current?.Id != id) return;
        // Told while the terminal is still the current one: whoever shows it keeps the pane before the list follows.
        try { ended(new(session, owner.Generation, end, seen)); }
        finally
        {
            inventory.Forget(id);
            attachment.Reset();
        }
    });
}
