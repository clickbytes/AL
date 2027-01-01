using AL.Session.Client;
using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

internal static class CpuRefusalChecks
{
    internal static async Task RunAsync()
    {
        await BrokenWritesAsync();
        await RefusedWritesAsync();
        await RefusalInsideABudgetAsync();
        await RefusalKeepsThePaneAsync();
        Console.WriteLine("PASS a refused CPU limit keeps the pane, restores a partial budget and says why");
        Console.WriteLine("PASS a CPU write with an unknown outcome reconnects only when the channel broke");
    }

    private static async Task BrokenWritesAsync()
    {
        var broken = await OutcomeAsync(new SessionConnectionException("broken", new IOException()));
        Check(broken is SessionConnectionException && broken.Message.StartsWith("CPU write outcome unknown", StringComparison.Ordinal));
        Check(await OutcomeAsync(new SessionLaneClosedException()) is SessionConnectionException);
        var failed = await OutcomeAsync(new SessionProtocolException(SessionErrorCodes.HostFailure));
        Check(SessionCallFailure.Classify(failed, default) == SessionCallFailureKind.Report &&
            failed.Message.StartsWith("CPU write outcome unknown", StringComparison.Ordinal));
    }

    private static async Task RefusedWritesAsync()
    {
        foreach (var code in SessionErrorCodes.All)
        {
            var unknown = code == SessionErrorCodes.HostFailure || code.EndsWith("_outcome_unknown", StringComparison.Ordinal);
            var refusal = new SessionProtocolException(code);
            var change = new CpuBudgetChange(new CpuAllocation(new(Guid.NewGuid(), Guid.NewGuid()), 100), 1, 2, 3);
            try
            {
                await new CpuLimitWrites().ApplyAsync(Guid.NewGuid(), 100, () => throw refusal, change);
                throw new InvalidOperationException("The refused write succeeded.");
            }
            catch (Exception result)
            {
                if (ReferenceEquals(result, refusal) == unknown || change.Unconfirmed != unknown)
                    throw new InvalidOperationException($"Wrong outcome for {code}.");
            }
        }
    }

    private static async Task RefusalInsideABudgetAsync()
    {
        var host = Guid.NewGuid();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var writes = new CpuLimitWrites();
        var values = new Dictionary<Guid, int> { [first] = 500, [second] = 400 };
        CpuBudgetChange[] changes =
        [
            new(new CpuAllocation(new(host, first), 200), 1, 2, 4),
            new(new CpuAllocation(new(host, second), 450), 1, 3, 5)
        ];
        var (result, severity) = await CpuBudgetApplication.ApplyChangesAsync(changes, () => true, async (change, limit, _) =>
        {
            var id = change.Allocation.Terminal.SessionId;
            if (limit is not { BasisPoints: int value })
            {
                change.Capture(Reading(values[id]), writes.Revision(id));
                return Reading(values[id]);
            }
            return await writes.ApplyAsync(id, value, () =>
            {
                if (id == second) throw new SessionProtocolException(SessionErrorCodes.LimitsUnavailable);
                values[id] = value;
                return Task.FromResult(Reading(value));
            }, change);
        });
        Check(values[first] == 500 && values[second] == 400);
        Check(severity == NoticeSeverity.Warning);
        Check(result.Contains("Restored 1 of 1", StringComparison.Ordinal) &&
            !result.Contains("unknown", StringComparison.Ordinal));
        Check(result.EndsWith(SessionFailure.DescribeProtocol(SessionErrorCodes.LimitsUnavailable),
            StringComparison.Ordinal));
    }

    private static async Task RefusalKeepsThePaneAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct = limit.Token;
        var session = new SessionInfo(Guid.NewGuid(), "cmd", 123, 456, 1, true, false);
        using var peer = new SessionReconnectChecks.Peer(Guid.NewGuid());
        var opens = 0;
        await using var controller = new SessionController(new SessionConnection(token =>
        {
            opens++;
            return peer.OpenAsync(null, token);
        }));
        var connecting = controller.StartAsync();
        await peer.InventoryAsync(session, ct);
        await connecting.WaitAsync(ct);
        var attaching = controller.AttachAsync(session.Id);
        await peer.ReplyAsync(await peer.ReceiveAsync("attach", ct), ct, session: session);
        await attaching.WaitAsync(ct);
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        controller.Changed += () => { if (controller.CanWrite) ready.TrySetResult(); };
        await peer.FrameAsync(session, ct);
        await ready.Task.WaitAsync(ct);

        var writing = controller.ReadResourcesAsync(session.Id, controller.ActiveWriter, new CpuWrite(100), ct);
        await peer.ReplyAsync(await peer.ReceiveAsync("resources", ct), ct, resources: Reading(500));
        await peer.ReplyAsync(await peer.ReceiveAsync("resources.limits", ct), ct,
            error: SessionErrorCodes.LimitsUnavailable);
        try
        {
            await writing.WaitAsync(ct);
            throw new InvalidOperationException("The refused limit was accepted.");
        }
        catch (SessionProtocolException failure) when (failure.Code == SessionErrorCodes.LimitsUnavailable) { }
        Check(opens == 1 && controller.Connected && controller.Current == session);
    }

    private static TerminalResourceSnapshot Reading(int value) => TerminalResourceSnapshot.Unsupported with
    {
        LocalCpuBasisPoints = ResourceReading<int>.Known(value)
    };

    private static async Task<Exception> OutcomeAsync(Exception failure)
    {
        var change = new CpuBudgetChange(new CpuAllocation(new(Guid.NewGuid(), Guid.NewGuid()), 100), 1, 2, 3);
        try { await new CpuLimitWrites().ApplyAsync(Guid.NewGuid(), 100, () => throw failure, change); }
        catch (Exception result)
        {
            Check(change.Unconfirmed);
            return result;
        }
        throw new InvalidOperationException("The failed write succeeded.");
    }

    private static void Check(bool success, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!success) throw new InvalidOperationException($"CPU refusal check failed at line {line}");
    }
}
