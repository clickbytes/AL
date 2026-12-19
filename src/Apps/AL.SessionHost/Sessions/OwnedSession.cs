using AL.Session.Contracts;
using System.Globalization;
using AL.Session.Transport;

namespace AL.SessionHost;

internal sealed partial class OwnedSession(ITerminalSession pty, string shell, Guid creator, Func<Guid, Task> retireWorker)
{
    private readonly WriterLease lease = new(creator);
    private readonly HashSet<Guid> members = [creator];
    private readonly SemaphoreSlim gate = new(1, 1);
    private TaskCompletionSource? membershipChanged;
    private bool closed;
    internal Guid Id { get; } = Guid.NewGuid();
    internal bool DrainFailed => pty.DrainFailed;
    internal bool Exited => pty.HasExited || DrainFailed;

    internal SessionInfo Describe(Guid client)
    {
        var current = lease.Current;
        bool exited = Exited;
        return new(Id, shell, pty.ProcessId, pty.StartedUtcTicks, current.Epoch,
            !exited && current.Writer == client, exited);
    }

    private void SignalMembershipChange()
    {
        membershipChanged?.TrySetResult();
        membershipChanged = null;
    }

    private Task RetireWriterAsync() => retireWorker(Id);

    private async Task LeaveAsync(Guid client)
    {
        if (!members.Remove(client)) return;
        var wasWriter = lease.Release(client);
        SignalMembershipChange();
        if (wasWriter) await RetireWriterAsync();
    }

    internal async Task DisconnectAsync(Guid client)
    {
        await gate.WaitAsync();
        try { await LeaveAsync(client); }
        finally { gate.Release(); }
    }

    internal async Task EndAsync()
    {
        await gate.WaitAsync();
        try { await EndUnderGateAsync(); }
        finally { gate.Release(); }
    }

    private async Task EndUnderGateAsync()
    {
        if (closed) return;
        closed = true;
        members.Clear();
        SignalMembershipChange();
        try { await RetireWriterAsync(); }
        finally
        {
            try { await pty.DisposeAsync(); }
            catch (Exception) when (pty.DrainFailed)
            {
                // TerminalSession releases its job before propagating a failed drain.
            }
        }
    }

    internal Task<Reply> ChangeDomainLimitAsync(Request request, Reply reply, CancellationToken ct, Func<Reply> apply) =>
        WithWriterAsync(request, reply, ct, () => Task.FromResult(apply()));

    internal async Task<Reply> WithWriterAsync(Request request, Reply reply, CancellationToken ct, Func<Task<Reply>> apply)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (closed) return reply with { Error = "session_closed" };
            if (!members.Contains(request.Client)) return reply with { Error = "not_attached" };
            if (Exited) return reply with { Error = "session_exited" };
            if (lease.Current.Check(request.Client, request.Epoch) is { } error) return reply with { Error = error };
            return await apply();
        }
        finally { gate.Release(); }
    }

    internal async Task<Reply> ExecuteAsync(Request request, Reply reply, CancellationToken ct)
    {
        if (request.Op == "follow")
        {
            Task signal, membership;
            await gate.WaitAsync(ct);
            try
            {
                if (closed) return reply with { Error = "session_closed" };
                if (!members.Contains(request.Client)) return reply with { Error = "not_attached" };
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
                if (request.After >= 0) await Task.Delay(4, ct);
            }
        }
        await gate.WaitAsync(ct);
        try
        {
            if (closed) return reply with { Error = "session_closed" };
            Guid client = request.Client;
            if (!members.Contains(client)) return reply with { Error = "not_attached" };
            switch (request.Op)
            {
                case "resources": return reply with { Resources = pty.ReadResources() };
                case "follow":
                case "read":
                    var info = Describe(client);
                    return reply with
                    {
                        Info = info,
                        Frame = request.After == pty.Offset ? null : pty.Snapshot(request.After)
                    };
            }

            if (Exited) return reply with { Error = "session_exited" };
            if (lease.Current.Check(client, request.Epoch) is { } error) return reply with { Error = error };
            switch (request.Op)
            {
                case "write":
                    using (var budget = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        budget.CancelAfter(TimeSpan.FromSeconds(3));
                        try { await pty.WriteAsync(request.Text!, budget.Token); }
                        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                        {
                            // Even a cancelled write may have transferred bytes. Do not retry.
                            return reply with { Error = "input_outcome_unknown" };
                        }
                    }
                    break;
                case "resize":
                    pty.Resize(request.Columns, request.Rows);
                    break;
                case "resources.cpu":
                    return pty.TrySetCpuLimit(int.Parse(request.Text!, CultureInfo.InvariantCulture))
                        ? reply with { Resources = pty.ReadResources() }
                        : reply with { Error = "cpu_limit_unavailable" };
                default: return reply with { Error = "unknown_op" };
            }
            return reply;
        }
        finally { gate.Release(); }
    }
}
