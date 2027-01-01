using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>
/// The terminal that a controller is attached to: joining and leaving it, its writer lease and the input that goes
/// to it.
/// </summary>
internal sealed class SessionAttachment(SessionConnection host, AttachmentState state, SessionCommands commands,
    SessionOutputFollower output, CancellationToken lifetime, Action changed, Action<string> setMessage,
    SessionReport report)
{
    private int pendingInputs;
    private long activation;

    /// <summary>Counts the attachments, so that a late reply can be told from one of the current attachment.</summary>
    internal long Activation => activation;
    internal int PendingInputs => pendingInputs;
    internal bool CanWrite => !lifetime.IsCancellationRequested && state.Ready;
    internal SessionTarget? ActiveWriter => CanWrite && state.Current is { } session
        ? new SessionTarget(session.Id, session.Epoch, activation) : null;

    internal Task AttachAsync(Guid id, bool keepTabs, Guid? expectedGeneration) => commands.CommandAsync(async token =>
    {
        if (expectedGeneration is Guid generation && host.Generation != generation)
        {
            report("The saved terminal belongs to another host.", NoticeSeverity.Warning);
            return;
        }
        if (state.Current?.Id == id)
            return;
        if (!keepTabs) await DetachCoreAsync(token);
        var owner = host.Owner;
        await TerminalEndQuery.UnlessEndedAsync(owner, id, async () =>
        {
            var joined = await owner.AttachAsync(id, token);
            // A reply of a connection that is gone is not a terminal of the current one.
            if (host.Current == owner) Attach(joined);
        }, token);
    }, SessionController.InputOperation.Attaching);

    /// <summary>Takes input control from whoever has it, or only claims a free lease.</summary>
    internal Task RequestControlAsync(bool onlyIfFree)
    {
        if (state.Current is not { Exited: false, CanWrite: false } session || host.Current is not { } owner)
            return Task.CompletedTask;
        var revision = activation;
        return commands.CommandAsync(async token =>
        {
            if (activation != revision || host.Current != owner ||
                state.Current is not { Exited: false, CanWrite: false } live || live.Id != session.Id ||
                (!onlyIfFree && live.Epoch != session.Epoch)) return;
            await TerminalEndQuery.UnlessEndedAsync(owner, live.Id, async () =>
            {
                var view = await SessionControl.RequestAsync(owner, live, onlyIfFree, token);
                if (!token.IsCancellationRequested && activation == revision && host.Current == owner &&
                    view is not null && state.Apply(view))
                    setMessage(CanWrite ? "You can type now" : "Another window has control. This pane is read-only.");
            }, token);
        }, onlyIfFree ? SessionController.InputOperation.CheckingControl : SessionController.InputOperation.TakingControl);
    }

    internal Task DetachAsync() => commands.CommandAsync(DetachCoreAsync);

    internal Task DetachAsync(Guid id) => commands.CommandAsync(async token =>
    {
        if (state.Current?.Id == id)
            await DetachCoreAsync(token);
        else
            await LeaveAsync(host.Owner, id, token);
    });

    /// <summary>Leaves the attached terminal. The caller holds the operation gate.</summary>
    internal async Task DetachCoreAsync(CancellationToken token)
    {
        if (state.Current is not { } session)
            return;
        state.Leaving = true;
        try { await LeaveAsync(host.Owner, session.Id, token); }
        finally { state.Leaving = false; }
        Reset();
        setMessage("The terminal keeps running in background.");
    }

    internal static async Task LeaveAsync(Connection owner, Guid id, CancellationToken token)
    {
        try { await owner.DetachAsync(id, token); }
        catch (InvalidOperationException gone) when (gone.Message is SessionErrorCodes.NotAttached or
            SessionErrorCodes.SessionMissing or SessionErrorCodes.SessionClosed or SessionErrorCodes.SessionExited) { }
    }

    /// <summary>Makes a terminal that the host has joined this client to the current one.</summary>
    internal void Attach(SessionInfo session)
    {
        Reset();
        state.Reset(session);
        output.Start(lifetime);
        setMessage(session.CanWrite ? "You can type now" : "Read-only");
    }

    internal void Reset()
    {
        activation++;
        state.Reset();
        changed();
    }

    internal Task WriteAsync(string text, Guid id, long epoch) =>
        ActiveWriter is { } target && target.Id == id && target.Epoch == epoch
            ? WriteAsync(text, target) : Task.CompletedTask;

    internal async Task<bool> WriteAsync(string text, SessionTarget target)
    {
        if (ActiveWriter != target) return false;
        if (pendingInputs >= 64)
        {
            report("Input queue full", NoticeSeverity.Warning);
            return false;
        }
        pendingInputs++;
        var acknowledged = false;
        try
        {
            await commands.RunAsync(async token =>
            {
                if (ActiveWriter == target)
                {
                    var owner = host.Owner;
                    await TerminalEndQuery.UnlessEndedAsync(owner, target.Id, async () =>
                    {
                        await owner.WriteAsync(target.Id, target.Epoch, text, token);
                        acknowledged = true;
                    }, token);
                }
            });
            return acknowledged;
        }
        finally
        {
            pendingInputs--;
        }
    }

    internal Task ResizeAsync((int Columns, int Rows) grid) =>
        ActiveWriter is { } target ? ResizeAsync(grid, target) : Task.CompletedTask;

    internal Task ResizeAsync((int Columns, int Rows) grid, SessionTarget target, Func<bool>? stillCurrent = null)
    {
        if (ActiveWriter != target)
            return Task.CompletedTask;
        return commands.RunAsync(async token =>
        {
            if (ActiveWriter != target || state.Size == grid || stillCurrent?.Invoke() == false)
                return;
            var owner = host.Owner;
            await TerminalEndQuery.UnlessEndedAsync(owner, target.Id, async () =>
            {
                await owner.ResizeAsync(target.Id, target.Epoch, grid.Columns, grid.Rows, token);
                if (ActiveWriter == target) state.Size = grid;
            }, token);
        });
    }
}
