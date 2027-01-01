using System.Diagnostics;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed class DevFaults(DevTerminals terminals, IWindowLife life, IDialogs dialogs) : IDisposable
{
    private static readonly TimeSpan CpuOutage = TimeSpan.FromSeconds(15);
    private IDisposable? restore;

    internal async Task LoseConnectionAsync()
    {
        var target = terminals.Focused();
        if (!await dialogs.ConfirmAsync("Simulate host connection lost",
            $"Drop the app's connection to the session host for {target.Label}. The shell keeps running on the host " +
            "and the app should reconnect by itself. Other terminals that share this connection are interrupted too.",
            "Drop connection", ConfirmationKind.Destructive)) return;
        if (life.Ending || !target.Current) return;
        var clock = Stopwatch.StartNew();
        await target.Controller.DevSimulateLossAsync();
        target.Notify(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"Connection loss injected · {(target.Controller.Connected ? "reconnected" : "not reconnected")} after {clock.Elapsed.TotalSeconds:0.0} s"),
            !target.Controller.Connected);
    }

    internal Task CpuOutageAsync()
    {
        var screen = terminals.Screen();
        foreach (var item in screen) item.Controller.DevReadingOutage.Start(CpuOutage);
        terminals.Focused().Notify($"CPU readings unavailable for {CpuOutage.TotalSeconds:0} s.");
        // A restart extends the outage; only the timer that sees it over announces the restore.
        restore?.Dispose();
        restore = DispatcherTimer.RunOnce(() =>
        {
            restore = null;
            if (life.Ending || screen.Any(item => item.Controller.DevReadingOutage.IsActive)) return;
            terminals.Focused().Notify("CPU readings restored.");
        }, CpuOutage);
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        restore?.Dispose();
        restore = null;
    }
}
