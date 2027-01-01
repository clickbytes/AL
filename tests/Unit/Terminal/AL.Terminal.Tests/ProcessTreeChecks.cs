using System.Diagnostics;
using AL.Session.Contracts;
using AL.Terminal;

/// <summary>A job without limits still ends the whole process tree of its terminal.</summary>
internal static class ProcessTreeChecks
{
    internal const string Parent = "tree-parent", Leaf = "tree-leaf";
    private const string Report = "AL-TREE";

    // Ends only a process that a failed check left behind.
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

    /// <summary>The child of the shell: it starts its own child and names both.</summary>
    internal static async Task RunParentAsync()
    {
        using var leaf = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, Leaf) { UseShellExecute = false })!;
        Console.WriteLine($"{Report} {Environment.ProcessId} {leaf.Id}");
        await Task.Delay(Lifetime);
    }

    internal static Task RunLeafAsync() => Task.Delay(Lifetime);

    internal static async Task RunAsync(CancellationToken ct)
    {
        await CheckAsync(terminal => terminal.StopProgramsAsync(), ct);
        await CheckAsync(terminal => terminal.DisposeAsync().AsTask(), ct);
        Console.WriteLine("PASS a terminal without limits ends its children and grandchildren, stopped or closed");
    }

    /// <summary>The job of the terminal has no limit, and none was asked for.</summary>
    internal static bool Unlimited(TerminalResourceSnapshot resources) => ((ResourceReadingState[])
        [
            resources.RequestedCpuBasisPoints.State, resources.RequestedMemoryBytes.State,
            resources.RequestedProcesses.State, resources.LocalCpuBasisPoints.State,
            resources.LocalMemoryBytes.State, resources.LocalProcesses.State
        ]).All(state => state == ResourceReadingState.Unconfigured);

    private static async Task CheckAsync(Func<TerminalSession, Task> end, CancellationToken ct)
    {
        await using var terminal = await TerminalSession.StartAsync("cmd", 120, 24, ct);
        Check(Unlimited(terminal.ReadResources()), "the shell has no limits");
        Check(terminal.ReadResources() is { Origin: LimitOrigin.None, Ceiling: null }, "nobody chose limits for it");
        await terminal.WriteAsync($"\"{Environment.ProcessPath}\" {Parent}\r", ct);
        var (childId, grandchildId) = await ReadReportAsync(terminal, ct);
        using var shell = Process.GetProcessById(terminal.ProcessId);
        using var child = Process.GetProcessById(childId);
        using var grandchild = Process.GetProcessById(grandchildId);
        Process[] tree = [shell, child, grandchild];
        // Open handles before the end, so that a reused process ID cannot be taken for one of these.
        foreach (var process in tree) _ = process.Handle;
        try
        {
            Check(tree.All(process => !process.HasExited), "the shell, its child and grandchild run");
            await end(terminal).WaitAsync(ct);
            foreach (var process in tree) await process.WaitForExitAsync(ct);
        }
        finally
        {
            foreach (var process in tree.Where(process => !process.HasExited)) process.Kill();
        }
    }

    private static async Task<(int Child, int Grandchild)> ReadReportAsync(ITerminalSession terminal, CancellationToken ct)
    {
        while (true)
        {
            foreach (var run in terminal.Snapshot(-1).Runs)
                if (run.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [Report, var child, var grandchild])
                    return (int.Parse(child), int.Parse(grandchild));
            await Task.Delay(20, ct);
        }
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
