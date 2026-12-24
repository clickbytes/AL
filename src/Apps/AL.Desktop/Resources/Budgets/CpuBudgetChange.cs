using AL.Session.Client;
using AL.Session.Contracts;

namespace AL.Desktop;

// One change follows one terminal through preflight, application and possible compensation.
internal sealed class CpuBudgetChange(CpuAllocation allocation, int hostPid, int processId, long startedUtcTicks)
{
    private (int Value, long Revision)? expected;
    internal CpuAllocation Allocation => allocation;
    internal int Previous { get; private set; }
    internal bool Unconfirmed { get; private set; }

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
    internal void Confirm(int value, long revision)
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

    internal async Task<TerminalResourceSnapshot> ApplyAsync(Guid id, int value,
        Func<Task<TerminalResourceSnapshot>> send, CpuBudgetChange? change = null)
    {
        if (!SessionCpuLimit.Valid(value)) throw new ArgumentOutOfRangeException(nameof(value));
        var revision = revisions[id] = ++nextRevision;
        change?.Sent();
        TerminalResourceSnapshot result;
        try { result = await send(); }
        catch (InvalidOperationException failure) when (failure.Message is SessionErrorCodes.Observer or SessionErrorCodes.StaleEpoch or
            SessionErrorCodes.NotAttached or SessionErrorCodes.SessionClosed or SessionErrorCodes.SessionMissing or SessionErrorCodes.SessionExited or
            SessionErrorCodes.InvalidCpuLimit or SessionErrorCodes.CpuLimitUnavailable or SessionErrorCodes.UnknownOp)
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
        if (result.LocalCpuBasisPoints is not { State: ResourceReadingState.Known, Value: int actual } || actual != value)
            throw new InvalidOperationException("Host did not confirm the requested cap. Refresh live limits.");
        change?.Confirm(value, revision);
        return result;
    }
}
