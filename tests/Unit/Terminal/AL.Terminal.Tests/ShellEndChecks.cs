using System.Diagnostics;
using AL.Terminal;
using static TerminalHelpers;

internal static class ShellEndChecks
{
    internal static async Task StopProgramsAsync()
    {
        using var timeout = new CancellationTokenSource(CheckLimits.Hang);
        await using (var terminal = await TerminalSession.StartAsync("powershell", 90, 24, timeout.Token))
        {
            using var root = Process.GetProcessById(terminal.ProcessId);
            using var child = Process.GetProcessById(await StartChildAsync(terminal, timeout.Token));
            _ = root.Handle;
            _ = child.Handle;
            Check(!root.HasExited && !child.HasExited, "shell and child are running before stop");
            await terminal.StopProgramsAsync().WaitAsync(timeout.Token);
            Check(root.HasExited && child.HasExited && terminal.LastFrame is null,
                "stop confirms both exits before console disposal");
            Console.WriteLine("PASS stopping the terminal job ends the live shell and child before disposal");
        }
    }

    internal static async Task OwnerCrashAsync()
    {
        using var timeout = new CancellationTokenSource(CheckLimits.Hang);
        var ownerStart = new ProcessStartInfo(Environment.ProcessPath!, "owner")
        {
            RedirectStandardOutput = true,
            UseShellExecute = false
        };
        using var owner = Process.Start(ownerStart) ?? throw new InvalidOperationException("owner start");
        try
        {
            var report = await owner.StandardOutput.ReadLineAsync(timeout.Token) ??
                throw new InvalidDataException("Owner exited without reporting a process tree.");
            var ids = report.Split(' ').Select(int.Parse).ToArray();
            using var root = Process.GetProcessById(ids[0]);
            using var child = Process.GetProcessById(ids[1]);
            // Open stable OS handles before killing the owner.
            _ = root.Handle;
            _ = child.Handle;
            owner.Kill();
            await owner.WaitForExitAsync(timeout.Token);
            await root.WaitForExitAsync(timeout.Token);
            await child.WaitForExitAsync(timeout.Token);
            Console.WriteLine("PASS owner crash ends the confirmed live shell and its descendant");
        }
        finally
        {
            if (!owner.HasExited)
                owner.Kill();
        }
    }

    // The owner that the crash check kills: a shell with a child, both reported, held until the kill.
    internal static async Task ServeOwnerAsync()
    {
        await using var terminal = await TerminalSession.StartAsync("powershell", 90, 24, default);
        int childId = await StartChildAsync(terminal, default);
        Console.WriteLine($"{terminal.ProcessId} {childId}");
        await Task.Delay(CheckLimits.Hang * 2);
    }
}
