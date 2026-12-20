namespace AL.Desktop;

// One palette entry: a title, a short label for messages and the run it starts.
internal sealed record StressPreset(string Id, string Title, string Label, StressSpec Template, string? Confirmation = null)
{
    internal StressSpec Create(string runId, string? stopDirectory) =>
        Template with { RunId = runId, StopDirectory = stopDirectory };
}

internal static class StressPresets
{
    private const string NoRunId = "";

    internal static readonly IReadOnlyList<StressPreset> All =
    [
        new("dev.stress.cpu25", "Dev · Stress CPU · 25% for 30 s", "CPU 25%", new(StressKind.Cpu, NoRunId, 30, Percent: 25)),
        new("dev.stress.cpu50", "Dev · Stress CPU · 50% for 30 s", "CPU 50%", new(StressKind.Cpu, NoRunId, 30, Percent: 50)),
        new("dev.stress.cpu80", "Dev · Stress CPU · 80% for 30 s", "CPU 80%", new(StressKind.Cpu, NoRunId, 30, Percent: 80),
            "This loads 80% of every logical processor for 30 seconds. The machine may feel slow until it ends. Use Dev · Stop stress to end it early."),
        new("dev.stress.mem256", "Dev · Stress memory · 256 MiB", "memory 256 MiB", new(StressKind.Memory, NoRunId, 15, Mib: 256)),
        new("dev.stress.mem1024", "Dev · Stress memory · 1 GiB", "memory 1 GiB", new(StressKind.Memory, NoRunId, 15, Mib: 1024),
            "This commits 1 GiB of memory for 15 seconds. Use Dev · Stop stress to end it early."),
        new("dev.stress.proc32", "Dev · Stress processes · 32", "processes 32", new(StressKind.Processes, NoRunId, 15, Count: 32))
    ];
}

// Why a stress command is greyed out for a terminal, or null when it can run.
internal static class StressAvailability
{
    internal static string? Reason(DevShell shell, string? profileLabel, bool canWrite, bool running, string? exePath)
    {
        if (shell == DevShell.Ssh) return "Stress tests need PowerShell or cmd; this terminal is remote (SSH).";
        if (shell != DevShell.PowerShell && shell != DevShell.Cmd)
            return $"Stress tests need PowerShell or cmd; this terminal runs {profileLabel ?? "another shell"}.";
        if (!canWrite) return "This terminal is read-only.";
        if (running) return "A stress test is already running in this terminal.";
        if (exePath is null || exePath.Length == 0) return "The application path is unknown.";
        var name = Path.GetFileNameWithoutExtension(exePath);
        if (name.Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            return "Stress tests need the published AL.Desktop executable, not the dotnet host.";
        return null;
    }
}
