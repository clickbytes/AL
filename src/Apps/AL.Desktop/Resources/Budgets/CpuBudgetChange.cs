using AL.Session.Client;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>A write of one CPU limit; without a value it removes the limit. A read has no write at all.</summary>
internal readonly record struct CpuWrite(int? BasisPoints);

// One change follows one terminal through preflight, application and possible compensation.
internal sealed class CpuBudgetChange(CpuAllocation allocation, int hostPid, int processId, long startedUtcTicks,
    LimitOrigin origin = LimitOrigin.None)
{
    private (int? Value, long Revision)? expected;
    internal CpuAllocation Allocation => allocation;
    internal int ProcessId => processId;
    internal int? Previous { get; private set; }
    internal bool Unconfirmed { get; private set; }

    /// <summary>Nothing sets a limit and the terminal started with its own, so it is not touched.</summary>
    internal bool Keeps => OwnLimits.Keeps(origin, allocation.BasisPoints);

    /// <summary>The CPU limit to write, which can depend on the one read before.</summary>
    internal int? Wanted => OwnLimits.Write(origin, allocation.BasisPoints, Previous);

    internal bool Matches(int host, SessionInfo session) =>
        host == hostPid && session.ProcessId == processId && session.StartedUtcTicks == startedUtcTicks;

    internal void Capture(TerminalResourceSnapshot reading, long revision)
    {
        Previous = SessionCpuLimit.Confirmed(reading);
        expected = (Previous, revision);
    }

    internal void Check(TerminalResourceSnapshot reading, long revision)
    {
        if (expected is not { } last || last.Value != SessionCpuLimit.Confirmed(reading) || last.Revision != revision)
            throw new InvalidOperationException("The CPU limit changed after review.");
    }

    internal void Sent() => Unconfirmed = true;
    internal void Rejected() => Unconfirmed = false;
    internal void Confirm(int? value, long revision)
    {
        expected = (value, revision);
        Unconfirmed = false;
    }
}

// Access is serialized by the controller gate, including Inspector and Commands. A later
// write of the same value still invalidates an older budget's permission to undo it.
internal sealed class CpuLimitWrites
{
    private readonly Dictionary<Guid, long> revisions = [];
    private long nextRevision;
    private const string UnknownOutcome = "CPU write outcome unknown. Refresh live limits.";

    internal long Revision(Guid id) => revisions.GetValueOrDefault(id);

    internal void Retain(SessionInfo[] sessions)
    {
        foreach (var id in revisions.Keys)
            if (!sessions.Any(s => s.Id == id)) revisions.Remove(id);
    }

    internal async Task<TerminalResourceSnapshot> ApplyAsync(Guid id, int? value,
        Func<Task<TerminalResourceSnapshot>> send, CpuBudgetChange? change = null)
    {
        if (value is int cap && !SessionCpuLimit.Valid(cap)) throw new ArgumentOutOfRangeException(nameof(value));
        var (result, revision) = await SendAsync(id, send, change);
        // Without a value the limit has to be gone, which the host reads as "not configured".
        var confirmed = result.LocalCpuBasisPoints is var read && (value is null
            ? read.State == ResourceReadingState.Unconfigured
            : read.State == ResourceReadingState.Known && read.Value == value);
        if (!confirmed)
            throw new InvalidOperationException("Host did not confirm the requested cap. Refresh live limits.");
        change?.Confirm(value, revision);
        return result;
    }

    /// <summary>Replaces all limits of a terminal. Its CPU limit changes too, so no budget may undo it.</summary>
    internal async Task<TerminalResourceSnapshot> ApplyLimitsAsync(Guid id, TerminalJobLimits limits,
        Func<Task<TerminalResourceSnapshot>> send)
    {
        var (result, _) = await SendAsync(id, send, null);
        return InForceLimits.Of(result) == limits ? result
            : throw new InvalidOperationException("Host did not confirm the requested limits. Refresh live limits.");
    }

    private async Task<(TerminalResourceSnapshot Result, long Revision)> SendAsync(Guid id,
        Func<Task<TerminalResourceSnapshot>> send, CpuBudgetChange? change)
    {
        var revision = revisions[id] = ++nextRevision;
        change?.Sent();
        TerminalResourceSnapshot result;
        try { result = await send(); }
        // The host refused and changed nothing, unless its code says that it cannot tell.
        catch (SessionProtocolException refusal) when (refusal.Code != SessionErrorCodes.HostFailure &&
            !refusal.Code.EndsWith("_outcome_unknown", StringComparison.Ordinal))
        {
            change?.Rejected();
            throw;
        }
        // The outcome is unknown either way. Only a broken channel also has to reconnect.
        catch (Exception failure) when (failure is SessionConnectionException or SessionLaneClosedException
            or OperationCanceledException)
        {
            throw new SessionConnectionException(UnknownOutcome, failure);
        }
        catch (Exception failure) when (failure is IOException or TimeoutException or InvalidOperationException
            or InvalidDataException)
        {
            throw new IOException(UnknownOutcome, failure);
        }
        return (result, revision);
    }
}
