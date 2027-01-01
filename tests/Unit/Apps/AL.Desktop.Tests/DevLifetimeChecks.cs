using AL.Desktop;
using AL.Session.Contracts;

internal static class DevLifetimeChecks
{
    internal static async Task RunAsync()
    {
        await GuardCommandsAsync();
        SeparateWindows();
        CheckWriter();
        CheckProcess();
    }

    private static async Task GuardCommandsAsync()
    {
        var mode = new DevMode();
        var window = new StandInLife();
        using var life = new DevLifetime(window);
        var notices = new StandInNotices();
        var count = 0;
        var palette = new DevPalette(mode, life, notices, () =>
            [new("Run", "", () => { count++; return Task.CompletedTask; }, Id: "dev.run")]);
        var enable = palette.Commands().Single();
        Require(enable.Id == "dev.enable" && enable.Secret == DevMode.Codes, "Only the secret command starts developer mode.");
        await enable.Execute();
        var commands = palette.Commands().ToArray();
        var run = commands.Single(command => command.Id == "dev.run");
        await run.Execute();
        await commands.Single(command => command.Id == "dev.disable").Execute();
        await run.Execute();
        Require(count == 1 && !mode.Enabled, "A stale palette entry cannot run after developer mode is disabled.");
        window.Ending = true;
        await enable.Execute();
        Require(!mode.Enabled && notices.Texts.Count == 2, "A closing window cannot enable developer mode.");
        mode.Enable();
        await run.Execute();
        Require(count == 1 && !palette.Commands().Any(), "Closing also rejects commands before disposal.");
    }

    private static void SeparateWindows()
    {
        using var first = new DevLifetime(new StandInLife());
        using var second = new DevLifetime(new StandInLife());
        using var run = CancellationTokenSource.CreateLinkedTokenSource(first.Token);
        var stops = 0;
        using var registration = first.Token.Register(() => stops++);
        first.Dispose();
        first.Dispose();
        Require(stops == 1 && first.Ending && run.IsCancellationRequested, "Close cancels the local run just once.");
        Require(!second.Ending && !second.Token.IsCancellationRequested, "Another window keeps its tools.");
    }

    private static void CheckWriter()
    {
        var writer = new SessionTarget(Guid.NewGuid(), 8, 3);
        Require(DevTerminal.HasWriter(writer, writer), "A command can use its original writer.");
        Require(!DevTerminal.HasWriter(null, null) && !DevTerminal.HasWriter(writer, null), "No input without a writer.");
        Require(!DevTerminal.HasWriter(writer, writer with { Id = Guid.NewGuid() }) &&
            !DevTerminal.HasWriter(writer, writer with { Epoch = 9 }) &&
            !DevTerminal.HasWriter(writer, writer with { Activation = 4 }),
            "Focus handoff or a new lease cannot redirect a pending command.");
    }

    private static void CheckProcess()
    {
        var process = new SessionInfo(Guid.NewGuid(), "cmd", 125, 700, 1, true, false);
        var created = ChaosSession.From(process);
        Require(created.Matches(process), "Churn recognizes a test process.");
        Require(!created.Matches(null) && !created.Matches(process with { Id = Guid.NewGuid() }) &&
            !created.Matches(process with { ProcessId = 126 }) && !created.Matches(process with { StartedUtcTicks = 701 }),
            "Churn cannot close an unrelated process or a reused PID.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
