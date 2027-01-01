using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>A second window takes the input of a terminal over, and closing it gives the input up.</summary>
internal static class PreviewTakeoverProbe
{
    internal static async Task CheckAsync(SessionController controller, SessionInfo session, SessionTarget oldWriter,
        TimeSpan budget)
    {
        var second = new TerminalWindow(diagnostic: true) { ShowActivated = false, ShowInTaskbar = false };
        var other = second.Controller;
        async Task WaitAsync(Func<bool> ready, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(ready))] string? step = null)
        {
            using var timeout = new CancellationTokenSource(budget);
            try { while (!ready()) await Task.Delay(20, timeout.Token); }
            catch (OperationCanceledException)
            {
                throw new TimeoutException($"Takeover timed out on {step}. First: {controller.Message}, second: {other.Message}.");
            }
        }

        second.Show();
        try
        {
            await other.StartAsync();
            await second.SelectAsync(session.Id);
            other = second.ActiveController;
            await WaitAsync(() => other.Frame is not null);
            if (other.Generation != controller.Generation || other.Current is not { CanWrite: false } observer ||
                observer.Id != session.Id || observer.ProcessId != session.ProcessId || observer.Epoch != oldWriter.Epoch)
                throw new InvalidOperationException("Second window did not join the original session as observer.");

            await other.TakeAsync();
            await WaitAsync(() => other.CanWrite && !controller.CanWrite && controller.Current?.Epoch == oldWriter.Epoch + 1);
            if (other.Current is not { } writer || writer.Id != session.Id || writer.ProcessId != session.ProcessId ||
                writer.Epoch != oldWriter.Epoch + 1 || controller.Current?.Id != session.Id)
                throw new InvalidOperationException("Takeover changed the session or advanced the epoch more than once.");
            await controller.WriteAsync("key FORMER WRITER\r", oldWriter);
            await DesktopProbe.DrawAsync(second.Terminal, f => f.Runs.Any(r => r.Text.Contains("KEY ACK SECOND WINDOW")),
                () => second.Terminal.DispatchInputAsync("key SECOND WINDOW\r"), budget);
            await WaitAsync(() => controller.Frame?.Runs.Any(run => run.Text.Contains("KEY ACK SECOND WINDOW")) == true);
            if (controller.Frame!.Runs.Any(run => run.Text.Contains("FORMER WRITER", StringComparison.Ordinal)))
                throw new InvalidOperationException("The former writer affected the shared session.");
        }
        finally
        {
            second.Close();
        }
        // Closing the writer advances the lease before a new takeover can be accepted.
        await WaitAsync(() => controller.Current is { CanWrite: false } released &&
            released.Id == session.Id && released.Epoch == oldWriter.Epoch + 2);
        await controller.TakeAsync();
        await WaitAsync(() => controller.CanWrite && controller.Current?.Epoch == oldWriter.Epoch + 3);
        if (controller.Current?.ProcessId != session.ProcessId)
            throw new InvalidOperationException("Reacquiring input after window close replaced the shell.");
    }
}
