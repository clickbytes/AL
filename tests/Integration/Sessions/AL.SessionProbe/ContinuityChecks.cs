using System.Diagnostics;
using AL.Session.Client;
using AL.Session.Contracts;

namespace AL.SessionProbe;

internal static class ContinuityChecks
{
    private const int Cycles = 20;

    internal static async Task RunAsync(CancellationToken ct)
    {
        Guid generation;
        int ownerPid;
        long ownerBirth;
        SessionInfo shell;
        await using (var creator = await SessionClient.OpenAsync(ct))
        {
            generation = creator.Generation;
            ownerPid = creator.OwnerProcessId;
            ownerBirth = creator.OwnerStartedUtcTicks;
            shell = await creator.CreateAsync("cmd", 90, 24, ct);
            await creator.WriteAsync(shell.Id, shell.Epoch, "set AL_CONTINUITY=0\r", ct);
            await creator.DetachAsync(shell.Id, ct);
        }

        using var process = Process.GetProcessById(shell.ProcessId);
        if (process.StartTime.ToUniversalTime().Ticks != shell.StartedUtcTicks)
            throw new InvalidOperationException("continuity_shell_birth");
        long lastEpoch = shell.Epoch;
        for (int cycle = 1; cycle <= Cycles; cycle++)
        {
            await using var client = await SessionClient.OpenAsync(ct);
            if (client.Generation != generation || client.OwnerProcessId != ownerPid ||
                client.OwnerStartedUtcTicks != ownerBirth)
                throw new InvalidOperationException("continuity_owner_changed");
            var view = await client.AttachAsync(shell.Id, ct);
            if (!view.CanWrite) view = await client.TakeAsync(shell.Id, view.Epoch, ct);
            if (view.Exited || !view.CanWrite || view.Epoch <= lastEpoch ||
                view.ProcessId != shell.ProcessId || view.StartedUtcTicks != shell.StartedUtcTicks)
                throw new InvalidOperationException("continuity_shell_changed");
            lastEpoch = view.Epoch;
            var prefix = $"AL-RETURN-{cycle}:";
            await client.WriteAsync(shell.Id, view.Epoch, "set /a AL_CONTINUITY+=1 >nul\r", ct);
            await client.WriteAsync(shell.Id, view.Epoch, $"echo {prefix}%AL_CONTINUITY%\r", ct);
            var observed = await OwnershipChecks.WaitForMarkerAsync(client, shell.Id, prefix, ct);
            if (observed.Marker != $"{prefix}{cycle}")
                throw new InvalidOperationException("continuity_counter_changed");
            Console.WriteLine($"cycle={cycle} generation={generation} owner={ownerPid}/{ownerBirth} terminal={shell.Id} shell={view.ProcessId}/{view.StartedUtcTicks} epoch={view.Epoch} counter={cycle}");
            if (cycle == Cycles) await client.CloseAsync(shell.Id, view.Epoch, ct);
            else await client.DetachAsync(shell.Id, ct);
        }
        await process.WaitForExitAsync(ct);
    }
}
