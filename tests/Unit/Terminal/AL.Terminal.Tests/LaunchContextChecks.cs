using AL.Session.Contracts;
using AL.Terminal;

/// <summary>The environment block and job limits of a launch that brings its own context.</summary>
internal static class LaunchContextChecks
{
    internal static async Task RunAsync(CancellationToken ct)
    {
        CheckBlocks();
        var shell = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        var variables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["SystemRoot"] = Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            ["AL_LAUNCH_MARKER"] = "from-context"
        };
        var context = new TerminalLaunchContext(variables, TerminalJobLimits.Agent);
        var provider = new WindowsTerminalProvider();
        await using (var agent = await provider.StartAgentAsync(shell, ["/d"], Environment.SystemDirectory,
            context, 100, 24, ct))
        {
            await agent.WriteAsync("set AL_\r", ct);
            await ExpectAsync(agent, "AL_LAUNCH_MARKER=from-context", ct);
            CheckLimits(agent, "agent");
        }
        await using var profileShell = await provider.StartProfileShellAsync("cmd", Environment.SystemDirectory,
            context, 100, 24, ct);
        await profileShell.WriteAsync("set AL_\r", ct);
        await ExpectAsync(profileShell, "AL_LAUNCH_MARKER=from-context", ct);
        CheckLimits(profileShell, "profile shell");
        Console.WriteLine("PASS launch context: sorted environment block, unchanged default block and agent job limits");
    }

    private static void CheckBlocks()
    {
        var block = new string(EnvironmentBlock.Build([new("b", "2"), new("A", "1"), new("a", "3"), new("_", "x=y")]));
        Check(block == "a=3\0b=2\0_=x=y\0\0" || block == "A=3\0b=2\0_=x=y\0\0", "sorted block without duplicate names");
        foreach (var invalid in (string[])["", "A=B", "A\0"])
        {
            try { EnvironmentBlock.Build([new(invalid, "x")]); }
            catch (ArgumentException) { continue; }
            throw new InvalidOperationException("Invalid variable name accepted.");
        }

        var windows = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        var temporary = Path.GetFullPath(Path.GetTempPath());
        var ordinary = new string(CommandLaunch.Prepare(Path.Combine(Environment.SystemDirectory, "cmd.exe"), [],
            Environment.SystemDirectory).Environment!);
        Check(ordinary == $"SystemDrive={windows[..2]}\0SystemRoot={windows}\0TEMP={temporary}\0TMP={temporary}\0\0",
            "CLI environment is unchanged");
        Check(ShellProcess.PrepareShell("cmd.exe", "/d").Environment is null, "ordinary shells inherit the host environment");
    }

    private static void CheckLimits(ITerminalSession terminal, string name)
    {
        var limits = TerminalJobLimits.Agent;
        var resources = terminal.ReadResources();
        Check(resources.LocalMemoryBytes.Value == limits.MemoryBytes && resources.RequestedMemoryBytes.Value == limits.MemoryBytes &&
            resources.LocalProcesses.Value == limits.Processes && resources.RequestedProcesses.Value == limits.Processes &&
            resources.LocalCpuBasisPoints.Value == limits.CpuBasisPoints, $"{name} job limits");
        Check(resources.Origin == LimitOrigin.Agent && resources.Ceiling is null, $"{name} limits come from the account");
        Check(terminal.TrySetLimits(limits with { CpuBasisPoints = 1000 }) && terminal.ReadResources().LocalCpuBasisPoints.Value == 1000, $"{name} CPU cap");
    }

    private static async Task ExpectAsync(ITerminalSession terminal, string marker, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(AL.Checks.CheckLimits.Hang);
        while (!terminal.Snapshot(-1).Runs.Any(run => run.Text.Contains(marker, StringComparison.Ordinal)))
            await Task.Delay(20, limit.Token);
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
