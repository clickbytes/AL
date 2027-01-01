using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>Limits for a probe. An ordinary shell has none, and the checks of the resource views change one.</summary>
internal static class ProbeLimits
{
    internal static void RequireNone(TerminalResourceSnapshot reading)
    {
        if (reading.LocalMemoryBytes.State != ResourceReadingState.Unconfigured ||
            reading.LocalProcesses.State != ResourceReadingState.Unconfigured ||
            reading.LocalCpuBasisPoints.State != ResourceReadingState.Unconfigured ||
            reading.RequestedCpuBasisPoints.State != ResourceReadingState.Unconfigured ||
            reading.AncestorCpuBasisPoints.State != ResourceReadingState.Unknown)
            throw new InvalidOperationException("An ordinary shell must start without limits.");
    }

    /// <summary>
    /// Gives the shown terminal the economical limits over a second connection, which holds the input control for that
    /// short time. The window has it again afterwards.
    /// </summary>
    internal static async Task GiveAsync(SessionController controller, TimeSpan budget)
    {
        var session = controller.Current ?? throw new InvalidOperationException("A limit needs a terminal.");
        using var timeout = new CancellationTokenSource(budget);
        await controller.DetachAsync();
        await using (var setter = await Connection.OpenAsync(timeout.Token))
        {
            var vacant = await setter.AttachAsync(session.Id, timeout.Token);
            var held = await setter.ClaimAsync(session.Id, vacant.Epoch, timeout.Token);
            await setter.SetLimitsAsync(session.Id, held.Epoch, TerminalJobLimits.Economical, timeout.Token);
            await setter.DetachAsync(session.Id, timeout.Token);
        }
        await controller.AttachAsync(session.Id, keepTabs: true);
        await controller.TakeAsync();
        while (!controller.CanWrite || controller.Frame is null) await Task.Delay(20, timeout.Token);
    }
}
