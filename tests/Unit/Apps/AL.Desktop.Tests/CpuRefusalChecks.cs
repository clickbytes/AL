using AL.Session.Client;
using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

internal static class CpuRefusalChecks
{
    internal static async Task RunAsync()
    {
        await BrokenWritesAsync();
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
