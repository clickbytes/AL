using System.Diagnostics;
using AL.Session.Contracts;
using AL.Session.Transport;

namespace AL.SessionHost;

internal sealed partial class OwnedSession(ITerminalSession pty, string shell, Guid creator, Func<Guid, Task> retireWorker, Guid? id = null,
    SessionEventBuffer? events = null, TimeProvider? clock = null) : IAgentProcess
{
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly WriterLease lease = new(creator);
    private readonly OpenPaste paste = new();
    private readonly FramePace pace = new();
    private readonly HashSet<Guid> members = [creator];
    private readonly SemaphoreSlim gate = new(1, 1);
    private TaskCompletionSource? membershipChanged;
    private bool closed, disposed;
    public Guid Id { get; } = id ?? Guid.NewGuid();
    internal Guid? ProfileId { get; init; }
    internal bool Closed => closed;
    internal bool CleanupFailed { get; private set; }

    /// <summary>
    /// A close has ended every program. Stays true while the console is still being ended, when it is not known yet
    /// whether the cleanup fails.
    /// </summary>
    internal bool ProgramsStopped { get; private set; }

    private void Record(Func<SessionStamp, SessionEvent> create)
    {
        var current = lease.Current;
        events?.Record(this, current.Epoch, members.Count, current.Writer != Guid.Empty, create);
    }

    internal void RecordEnd(SessionEndReason reason, bool failed) =>
        Record(stamp => new SessionEnded(stamp, reason, failed || CleanupFailed));

    internal bool DrainFailed => pty.DrainFailed;
    internal bool Exited => pty.HasExited || DrainFailed;
    public ProgramReport? Program => pty.ReadProgram();
    int IAgentProcess.ProcessId => pty.ProcessId;
    long IAgentProcess.StartedUtcTicks => pty.StartedUtcTicks;
    string? IAgentProcess.Title => pty.ReadTitle();
    internal SessionInfo Describe(Guid client)
    {
        var current = lease.Current;
        bool exited = Exited;
        return new(Id, shell, pty.ProcessId, pty.StartedUtcTicks, current.Epoch,
            !exited && current.Writer == client, exited, pty.Bells);
    }

    private void SignalMembershipChange()
    {
        membershipChanged?.TrySetResult();
        membershipChanged = null;
    }

    private Task RetireWriterAsync() => retireWorker(Id);

    // Called under the gate when the writer changes, before the next one can type.
    private async Task ClosePasteAsync()
    {
        if (!paste.Active || Exited) return;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        try
        {
            await WritePasteEndAsync(limit.Token);
        }
        // Whatever fails, the writer still changes and its worker is retired.
        catch (Exception failure)
        {
            if (failure is not OperationCanceledException) HostFailures.Report("sessions.paste", failure);
            paste.Owe();
        }
    }

    private async Task WritePasteEndAsync(CancellationToken ct)
    {
        // The program may have ended since then, and a shell would show the marker as text.
        if (pty.Snapshot(pty.Offset).BracketedPaste) await pty.WriteAsync(OpenPaste.End, ct);
        paste.Written(OpenPaste.End);
    }

    private async Task LeaveAsync(Guid client)
    {
        if (!members.Contains(client)) return;
        var wasWriter = lease.Release(client);
        if (wasWriter) Record(stamp => new WriterChanged(stamp, false));
        members.Remove(client);
        Record(stamp => new SessionDetached(stamp));
        SignalMembershipChange();
        if (!wasWriter) return;
        await ClosePasteAsync();
        await RetireWriterAsync();
    }

    internal async Task DisconnectAsync(Guid client)
    {
        await gate.WaitAsync();
        try { await LeaveAsync(client); }
        finally { gate.Release(); }
    }

    /// <summary>Must be asked before the end, which takes the exit code with it.</summary>
    internal async Task<SessionEnd> SummarizeAsync(SessionEndReason reason)
    {
        await gate.WaitAsync();
        try { return Summarize(reason); }
        finally { gate.Release(); }
    }

    private SessionEnd Summarize(SessionEndReason reason)
    {
        var ran = (long)Math.Max(0, (time.GetUtcNow().UtcDateTime - new DateTime(pty.StartedUtcTicks, DateTimeKind.Utc)).TotalMilliseconds);
        // A terminal that AL ended has no program left to report on.
        if (closed) return new(Id, shell, SessionEndReason.Closed, null, ran, null);
        return new(Id, shell, DrainFailed ? SessionEndReason.DrainFailure : reason, pty.ExitCode, ran, null);
    }

    /// <summary>Asked after the end, because only then is the last screen complete.</summary>
    internal SessionEnd WithLastFrame(SessionEnd end) =>
        end.Reason == SessionEndReason.Closed ? end : end with { Frame = pty.LastFrame };

    internal async Task EndAsync()
    {
        await gate.WaitAsync();
        try { await EndUnderGateAsync(); }
        finally { gate.Release(); }
    }

    private void MarkClosed()
    {
        closed = true;
        members.Clear();
        SignalMembershipChange();
    }

    // Both close operations hold the writer gate until the programs have stopped.
    private async Task StopUnderGateAsync()
    {
        // Before the terminal counts as closed, so that nobody takes it for one whose programs have stopped.
        CleanupFailed = true;
        MarkClosed();
        try { await RetireWriterAsync(); }
        finally { await pty.StopProgramsAsync(); }
        CleanupFailed = DrainFailed;
        ProgramsStopped = !DrainFailed;
    }

    private async Task EndUnderGateAsync()
    {
        if (disposed) return;
        disposed = true;
        var wasClosed = closed;
        var stopFailed = wasClosed && CleanupFailed;
        CleanupFailed = true;
        if (!wasClosed) MarkClosed();
        try
        {
            if (!wasClosed) await RetireWriterAsync();
        }
        finally { await pty.DisposeAsync(); }
        CleanupFailed = stopFailed || DrainFailed;
    }

    internal async Task<Reply> WithWriterAsync(Request request, Reply reply, CancellationToken ct, Func<Task<Reply>> apply)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (closed) return reply with { Error = SessionErrorCodes.SessionClosed };
            if (!members.Contains(request.Client)) return reply with { Error = SessionErrorCodes.NotAttached };
            if (Exited) return reply with { Error = SessionErrorCodes.SessionExited };
            if (lease.Current.Check(request.Client, request.Epoch) is { } error) return reply with { Error = error };
            return await apply();
        }
        finally { gate.Release(); }
    }

    internal async Task<Reply> ExecuteAsync(Request request, Reply reply, CancellationToken ct)
    {
        if (request.Op == "read")
        {
            Task signal, membership;
            await gate.WaitAsync(ct);
            try
            {
                if (closed) return reply with { Error = SessionErrorCodes.SessionClosed };
                if (!members.Contains(request.Client)) return reply with { Error = SessionErrorCodes.NotAttached };
                signal = pty.ChangedAfterAsync(request.After);
                membership = (membershipChanged ??= new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
            }
            finally { gate.Release(); }

            // Do not hold the session lock while idle. Recheck attachment on wake.
            if (!signal.IsCompleted)
            {
                using var wake = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var timeout = Task.Delay(TimeSpan.FromSeconds(1), wake.Token);
                await Task.WhenAny(signal, membership, timeout);
                wake.Cancel();
            }
            if (signal.IsCompleted)
            {
                await signal;
                // Combine command echo and application output before serializing a full grid.
                if (request.After >= 0) await PreciseDelay.WaitAsync(pace.Wait(Stopwatch.GetTimestamp()), ct);
            }
        }
        await gate.WaitAsync(ct);
        try
        {
            if (closed) return reply with { Error = SessionErrorCodes.SessionClosed };
            Guid client = request.Client;
            if (!members.Contains(client)) return reply with { Error = SessionErrorCodes.NotAttached };
            switch (request.Op)
            {
                case TerminalHistoryPage.Operation:
                    if (lease.Current.Epoch != request.Epoch) return reply with { Error = SessionErrorCodes.StaleEpoch };
                    if (pty is not ITerminalHistory history) return reply with { Error = SessionErrorCodes.UnknownOp };
                    if (!TerminalHistoryPage.TryParse(request.Text, out var offset, out var before, out var count))
                        return reply with { Error = SessionErrorCodes.InvalidCursor };
                    ct.ThrowIfCancellationRequested();
                    return reply with { History = history.ReadPage(offset, before, count) };
                case "read":
                    var described = Describe(client);
                    var frame = request.After == pty.Offset ? null : pty.Snapshot(request.After);
                    var signals = pty.ReadSignals();
                    if (frame is not null) pace.Sent(Stopwatch.GetTimestamp());
                    return reply with { Info = described, Frame = frame, Signals = signals };
            }

            if (Exited) return reply with { Error = SessionErrorCodes.SessionExited };
            if (lease.Current.Check(client, request.Epoch) is { } error) return reply with { Error = error };
            switch (request.Op)
            {
                case "write":
                    using (var budget = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        budget.CancelAfter(TimeSpan.FromSeconds(3));
                        try
                        {
                            if (paste.Owed) await WritePasteEndAsync(budget.Token);
                            paste.Writing(request.Text!);
                            await pty.WriteAsync(request.Text!, budget.Token);
                            paste.Written(request.Text!);
                        }
                        // A failed drain ends the session instead.
                        catch (Exception failure) when (!ct.IsCancellationRequested && !DrainFailed)
                        {
                            // Even a cancelled or failed write may have transferred bytes. Do not retry.
                            if (failure is not OperationCanceledException) HostFailures.Report("sessions.write", failure);
                            return reply with { Error = SessionErrorCodes.InputOutcomeUnknown };
                        }
                    }
                    break;
                case "resize":
                    pty.Resize(request.Columns, request.Rows);
                    break;
                default: return reply with { Error = SessionErrorCodes.UnknownOp };
            }
            return reply;
        }
        finally { gate.Release(); }
    }
}
