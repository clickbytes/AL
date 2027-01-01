using System.Diagnostics;
using AL.Session.Contracts;
using AL.Terminal;
using static TerminalHelpers;

internal static class ExtensionTerminalChecks
{
    internal static async Task RunAsync(CancellationToken ct)
    {
        IExtensionTerminalProvider provider = new WindowsExtensionTerminalProvider();
        var workspace = TestFolder.Create("al-extension-terminal-");
        {
            File.WriteAllText(Path.Combine(workspace.FullName, "extension-terminal-fixture-mode"), "");
            var executable = Environment.ProcessPath!;
            const long memory = 128L << 20;
            await RejectAsync("fixture.terminal extra", 275, memory, 1);
            await RejectAsync("fixture.terminal", 501, memory, 1);
            await RejectAsync("fixture.terminal", 275, 0, 1);
            await RejectAsync("fixture.terminal", 275, (64L << 20) - 1, 1);
            await RejectAsync("fixture.terminal", 275, memory, 3);
            await RejectAsync("fixture.terminal", 275, (384L << 20) + 1, 1);

            await using var terminal = await provider.StartExtensionSessionAsync(executable, "fixture.terminal", workspace.FullName,
                275, memory, 1, 100, 24, ct);
            using var process = Process.GetProcessById(terminal.ProcessId);
            var first = await WaitFor(terminal, frame => Contains(frame, "EXT-TERMINAL-FIXTURE-READY"));
            var resources = terminal.ReadResources();
            Check(resources.RequestedCpuBasisPoints.Value == 275 && resources.LocalCpuBasisPoints.Value == 275 &&
                resources.RequestedMemoryBytes.Value == (ulong)memory && resources.LocalMemoryBytes.Value == (ulong)memory &&
                resources.RequestedProcesses.Value == 1 && resources.LocalProcesses.Value == 1 && resources.ActiveProcesses.Value == 1,
                "external terminal requested and real job limits");
            Check(!SetCpu(terminal, 276) && SetCpu(terminal, 200) && !SetCpu(terminal, 500) &&
                terminal.ReadResources().LocalCpuBasisPoints.Value == 200 && SetCpu(terminal, 275),
                "external terminal live CPU ceiling cannot exceed the original grant");
            Check(terminal.ReadResources() is { Origin: LimitOrigin.Extension } read &&
                read.Ceiling == new TerminalJobLimits(275, (ulong)memory, 1), "external terminal ceiling is its grant");
            terminal.Resize(91, 27);
            var resized = terminal.Snapshot(first.Offset);
            Check(resized is { Columns: 91, Rows: 27 }, "external terminal resize");
            await terminal.WriteAsync("extension-live-input\r", ct);
            await WaitFor(terminal, frame => Contains(frame, "EXT-TERMINAL-ACK extension-live-input"));
            await terminal.DisposeAsync();
            await process.WaitForExitAsync(ct);
            Console.WriteLine("PASS external terminal fixed argv, ConPTY input/resize, manifest caps and teardown");

            async Task RejectAsync(string capability, int cpu, long bytes, int processes)
            {
                try
                {
                    await using var invalid = await provider.StartExtensionSessionAsync(executable, capability, workspace.FullName,
                        cpu, bytes, processes, 100, 24, ct);
                }
                catch (ArgumentException) { return; }
                throw new InvalidOperationException("Invalid external terminal declaration was accepted.");
            }
        }
        workspace.Remove();
    }
}
