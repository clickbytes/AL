using AL.Desktop;
using AL.Session.Contracts;
using AL.Workspaces;

internal static class ResourceRoutingChecks
{
    private enum Interruption { None, Refusal, Ownership, OtherValue, LaterWrite, MissingReply }

    internal static async Task RunAsync()
    {
        CheckPermissions();
        await CancelViewAsync();
        foreach (var interruption in Enum.GetValues<Interruption>())
            await BudgetAsync(interruption);
        Console.WriteLine("PASS resource target identity, UI cancellation, budget rollback, later edits and unknown outcome");
    }

    private static TerminalResourceSnapshot Reading(int value) => TerminalResourceSnapshot.Unsupported with
    {
        RequestedCpuBasisPoints = ResourceReading<int>.Known(value),
        LocalCpuBasisPoints = ResourceReading<int>.Known(value),
        LocalMemoryBytes = new(ResourceReadingState.Unconfigured, null),
        LocalProcesses = new(ResourceReadingState.Unconfigured, null)
    };

    private static void CheckPermissions()
    {
        var id = Guid.NewGuid();
        var info = new SessionInfo(id, "shell", 10, 123, 2, true, false);
        var target = new ResourceTarget(Guid.NewGuid(), Guid.NewGuid(), id, 2, false, new SessionTarget(id, 2, 1), 0);
        var view = new ResourceViewState(target, info, "shell", Reading(500), null, null, false);
        Check(view.CanApply && SessionCpuLimit.CanApply(info, target.Writer));
        foreach (var changed in new[] { info with { CanWrite = false }, info with { Exited = true },
                     info with { Epoch = 3 }, info with { Id = Guid.NewGuid() } })
        {
            Check(!(view with { Session = changed }).CanApply && !SessionCpuLimit.CanApply(changed, target.Writer));
            Check(!SessionCpuLimit.IsWriter(changed, id, 2));
        }
        Check(!(view with { Target = target with { Writer = null } }).CanApply);
        Check(!(view with { Resources = TerminalResourceSnapshot.Unsupported }).CanApply);
        Check(!SessionCpuLimit.Valid(0) && SessionCpuLimit.Valid(1) &&
              SessionCpuLimit.Valid(4000) && !SessionCpuLimit.Valid(4001));
        var change = new CpuBudgetChange(new CpuAllocation(new WorkspaceSessionLink(target.Generation, id), 100),
            12, info.ProcessId, info.StartedUtcTicks);
        Check(change.Matches(12, info) && !change.Matches(13, info) &&
              !change.Matches(12, info with { ProcessId = 11 }) && !change.Matches(12, info with { StartedUtcTicks = 124 }));
    }

    private static async Task CancelViewAsync()
    {
        using var cancel = new CancellationTokenSource();
        var exchange = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var view = SessionResourceAccess.WaitForViewAsync(exchange.Task, cancel.Token);
        cancel.Cancel();
        try
        {
            await view.WaitAsync(TimeSpan.FromSeconds(2));
            throw new InvalidOperationException("closed view received a reply");
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        Check(!exchange.Task.IsCompleted);
        exchange.SetException(new IOException("late transport failure"));
    }

    private static async Task BudgetAsync(Interruption interruption)
    {
        var host = Guid.NewGuid();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var writes = new CpuLimitWrites();
        var values = new Dictionary<Guid, int> { [first] = 500, [second] = 400 };
        var effects = new List<(Guid Id, int Limit)>();
        var ownsFirst = true;
        var changes = new[]
        {
            new CpuBudgetChange(new CpuAllocation(new(host, second), 450), 1, 3, 5),
            new CpuBudgetChange(new CpuAllocation(new(host, first), 200), 1, 2, 4)
        };
        var verified = new List<int>();
        var (result, severity) = await CpuBudgetApplication.ApplyChangesAsync(changes, () => ownsFirst, Request, verified.Add);
        Check(verified.SequenceEqual(interruption == Interruption.None ? [1, 2] : [1]));
            // The severity comes with the result, not from its wording.
            Check(severity == (result.StartsWith("Stopped") ? NoticeSeverity.Warning : NoticeSeverity.Success));
        Check(effects[0] == (first, 200));
        if (interruption == Interruption.None)
            Check(result.StartsWith("Verified 2 ") && values[first] == 200 && values[second] == 450);
        else
        {
            Check(result.StartsWith("Stopped. Verified 1 "));
            if (interruption == Interruption.Refusal)
                Check(result.Contains("Restored 1 of 1") && values[first] == 500 && effects.Count == 2);
            else
            {
                Check(result.Contains("Partial changes") && values[first] == (interruption == Interruption.OtherValue ? 300 : 200));
                Check(result.Contains(interruption == Interruption.MissingReply ? "PID 2, 3" : "PID 2"));
                Check(effects.Count == (interruption == Interruption.MissingReply ? 2 : 1));
                Check(result.Contains("outcome is unknown") == (interruption == Interruption.MissingReply));
            }
        }

        async Task<TerminalResourceSnapshot> Request(CpuBudgetChange change, CpuWrite? limit, bool restoring)
        {
            var id = change.Allocation.Terminal.SessionId;
            if (id == first && !ownsFirst) throw new InvalidOperationException("stale_epoch");
            var reading = Reading(values[id]);
            if (limit is not { BasisPoints: int value })
            {
                change.Capture(reading, writes.Revision(id));
                return reading;
            }
            change.Check(reading, writes.Revision(id));
            var result = await writes.ApplyAsync(id, value, () =>
            {
                if (id == second && interruption is not (Interruption.None or Interruption.MissingReply))
                    throw new AL.Session.Client.SessionProtocolException("limits_unavailable");
                effects.Add((id, value));
                values[id] = value;
                if (id == second && interruption == Interruption.MissingReply) throw new IOException("lost reply");
                return Task.FromResult(Reading(value));
            }, change);
            if (id == first && !restoring)
            {
                if (interruption == Interruption.Ownership) ownsFirst = false;
                if (interruption == Interruption.OtherValue) values[first] = 300;
                if (interruption == Interruption.LaterWrite)
                    await writes.ApplyAsync(first, value, () => Task.FromResult(Reading(value)));
            }
            return result;
        }
    }

    private static void Check(bool success, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!success) throw new InvalidOperationException($"Resource routing failed at line {line}");
    }
}
