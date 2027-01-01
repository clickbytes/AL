namespace AL.Desktop;

internal sealed class DevChaos(DevTerminals terminals, DevLifetime life, SessionController host, DevActivity begin,
    DevChurn churn, DevFlood output, DevFaults faults, DevHud hud)
{
    private bool running;

    internal IEnumerable<WorkspaceCommand> Commands()
    {
        var focused = terminals.Focused();
        var flood = ChaosFlood.Unavailable(focused.Shell, focused.CanWrite, output.Running);
        yield return ChaosCommand("Dev · Flood output · 100k lines", "flood", "stress output lines",
            () => output.StartAsync(ChaosFlood.Small), flood);
        yield return ChaosCommand("Dev · Flood output · 1M lines", "flood.million", "stress output lines million",
            () => output.StartAsync(ChaosFlood.Large), flood);
        yield return ChaosCommand("Dev · Stop flood", "flood.stop", "interrupt ctrl c",
            output.StopAsync, !output.Running ? "No flood is running." : null);

        var busy = BusyReason();
        yield return ChaosCommand("Dev · Churn panes · 50 cycles", "churn.panes", "split close leak handles",
            () => Start(churn.PanesAsync), busy ?? churn.PaneReason());
        yield return ChaosCommand("Dev · Churn sessions · 20 cycles", "churn.sessions", "terminals create close orphans leak",
            () => Start(churn.SessionsAsync), busy ?? churn.SessionReason());

        yield return ChaosCommand("Dev · Simulate host connection lost · test session", "fault.loss.test",
            "disconnect reconnect fault", () => Start(churn.LossAsync), busy ?? churn.SessionReason());
        yield return ChaosCommand("Dev · Simulate host connection lost · focused terminal", "fault.loss.focused",
            "disconnect reconnect fault", faults.LoseConnectionAsync, host.Connected ? null : "The session host is not connected.");
        yield return ChaosCommand("Dev · Simulate unavailable CPU reading (15 s)", "fault.cpu",
            "resource sampler null gap fault", faults.CpuOutageAsync, null);
        yield return ChaosCommand(hud.Shown ? "Dev · Frame HUD (on)" : "Dev · Frame HUD", "hud",
            "fps frame time hitch overlay", hud.ToggleAsync, null);
    }

    private static WorkspaceCommand ChaosCommand(string title, string name, string aliases, Func<Task> run, string? unavailable) =>
        new(title, "", run, aliases, PaletteCategory.Dev, Id: $"dev.chaos.{name}", UnavailableReason: unavailable);

    // Long runs go to the background so the palette is free at once.
    private Task Start(Func<CancellationToken, Task<ChaosVerdict>> run)
    {
        _ = UiCommand.RunAsync(() => RunAsync(run), "Dev chaos test");
        return Task.CompletedTask;
    }

    private string? BusyReason() => running ? "A chaos test is already running." : null;

    private async Task RunAsync(Func<CancellationToken, Task<ChaosVerdict>> run)
    {
        if (running || life.Ending) return;
        running = true;
        try
        {
            using var activity = begin("Running chaos test…");
            var verdict = await run(life.Token);
            if (life.Ending) return;
            ChaosLog.Append(verdict.Summary);
            terminals.Focused().Notify(verdict.Summary, !verdict.Pass);
        }
        catch (OperationCanceledException) when (life.Ending) { }
        finally { running = false; }
    }
}
