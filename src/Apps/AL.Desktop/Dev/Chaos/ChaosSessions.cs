using System.Diagnostics;
using AL.Session.Contracts;

namespace AL.Desktop;

// A session created by a chaos test. Only these are ever closed or counted.
internal sealed record ChaosSession(Guid Id, int ProcessId, long StartedUtcTicks);

internal static class ChaosSessions
{
    // Sessions that are still listed live on the host, or whose shell process is still running.
    internal static IReadOnlyList<ChaosSession> FindOrphans(IEnumerable<ChaosSession> created,
        IEnumerable<SessionInfo> inventory, Func<ChaosSession, bool> processAlive)
    {
        var listed = inventory.Where(session => !session.Exited).Select(session => session.Id).ToHashSet();
        return created.Where(session => listed.Contains(session.Id) || processAlive(session)).ToArray();
    }

    // The process is the session's own when its start time matches the session start (PIDs get reused).
    internal static bool ProcessAlive(ChaosSession session)
    {
        try
        {
            using var process = Process.GetProcessById(session.ProcessId);
            if (process.HasExited) return false;
            var started = process.StartTime.ToUniversalTime().Ticks;
            return Math.Abs(started - session.StartedUtcTicks) < TimeSpan.TicksPerSecond * 10;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or
            System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return false;
        }
    }

    internal static async Task<ChaosSession?> OpenAsync(SessionController creator, string shell)
    {
        await creator.CreateAsync(shell, (80, 24));
        return creator.Current is { Exited: false } session
            ? new(session.Id, session.ProcessId, session.StartedUtcTicks) : null;
    }

    // Closes a session this controller created. Takes control back first when a lost connection left it with another writer.
    internal static async Task<bool> CloseAsync(SessionController owner, ChaosSession target)
    {
        if (owner.Current?.Id != target.Id) await owner.AttachAsync(target.Id);
        if (owner.Current is { Exited: false, CanWrite: false } watching && watching.Id == target.Id) await owner.TakeAsync();
        if (owner.Current is not { CanWrite: true, Exited: false } session || session.Id != target.Id) return false;
        await owner.CloseAsync(session.Id, session.Epoch);
        return true;
    }

    // Polls the host inventory until none of the created sessions is left, or the grace time ends.
    internal static async Task<IReadOnlyList<ChaosSession>> WaitForOrphansAsync(SessionController owner,
        IReadOnlyList<ChaosSession> created, TimeSpan grace, CancellationToken cancellation)
    {
        var deadline = Stopwatch.StartNew();
        IReadOnlyList<ChaosSession> orphans = created;
        while (true)
        {
            var inventory = await owner.ReadSessionHostInventoryAsync(cancellation);
            orphans = FindOrphans(created, inventory?.Sessions ?? [], ProcessAlive);
            if (orphans.Count == 0 || deadline.Elapsed > grace) return orphans;
            await Task.Delay(250, cancellation);
        }
    }
}
