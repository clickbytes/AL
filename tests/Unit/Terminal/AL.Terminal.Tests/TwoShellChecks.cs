using System.Diagnostics;
using AL.Session.Contracts;
using AL.Terminal;
using static TerminalHelpers;

/// <summary>A PowerShell and a CMD side by side: their output, job limits, resize, interrupt and disposal.</summary>
internal static class TwoShellChecks
{
    internal static async Task RunAsync()
    {
        using var timeout = new CancellationTokenSource(CheckLimits.Hang);
        await using (var powershell = await TerminalSession.StartAsync("powershell", 90, 24, timeout.Token))
        await using (var cmd = await TerminalSession.StartAsync("cmd", 90, 24, timeout.Token))
        {
            using var psProcess = Process.GetProcessById(powershell.ProcessId);
            using var cmdProcess = Process.GetProcessById(cmd.ProcessId);
            Check(powershell.ProcessId != cmd.ProcessId && powershell.StartedUtcTicks == psProcess.StartTime.ToUniversalTime().Ticks,
                "distinct live identities");
            await powershell.WriteAsync("'AL-'+'POWERSHELL-READY'\r", timeout.Token);
            await cmd.WriteAsync("echo AL-CMD-READY\r", timeout.Token);
            var ps = await WaitFor(powershell, f => Contains(f, "AL-POWERSHELL-READY"));
            var first = await WaitFor(cmd, f => Contains(f, "AL-CMD-READY"));
            Check(!Contains(first, "AL-POWERSHELL-READY") && !Contains(ps, "AL-CMD-READY"), "stream isolation");

            // Like PowerShell -> npm/Node -> native CLI, without depending on installed global packages.
            await powershell.WriteAsync("$env:AL_NESTED='NESTED'; cmd.exe /d /c 'cmd.exe /d /c echo AL-%AL_NESTED%-READY'\r", timeout.Token);
            await WaitFor(powershell, frame => Contains(frame, "AL-NESTED-READY"));
            Console.WriteLine("PASS PowerShell launches a wrapper and its native child in one job");

            timeout.CancelAfter(CheckLimits.Hang);
            ITerminalSession measured = cmd;
            var beforeUsage = measured.ReadResources();
            Check(ProcessTreeChecks.Unlimited(beforeUsage) && ProcessTreeChecks.Unlimited(powershell.ReadResources()),
                "ordinary shells start without limits");
            Check(beforeUsage.AncestorCpuBasisPoints.State == ResourceReadingState.Unknown &&
                beforeUsage.AncestorMemoryBytes.State == ResourceReadingState.Unknown &&
                beforeUsage.AncestorProcesses.State == ResourceReadingState.Unknown, "ancestor limits remain unknown");
            Check(beforeUsage.TotalCpuTime100ns is { State: ResourceReadingState.Known, Value: >= 0 } &&
                beforeUsage.CurrentJobCommitBytes is { State: ResourceReadingState.Known, Value: > 0 } &&
                beforeUsage.PeakJobMemoryBytes is { State: ResourceReadingState.Known, Value: > 0 } &&
                beforeUsage.ActiveProcesses is { State: ResourceReadingState.Known, Value: 1 }, "live job accounting");
            var commitScript = """
                $size = 32MB
                $buffer = [Runtime.InteropServices.Marshal]::AllocHGlobal($size)
                for ($offset = 0; $offset -lt $size; $offset += 4096) {
                    [Runtime.InteropServices.Marshal]::WriteByte($buffer, $offset, 1)
                }
                Write-Output AL-COMMIT-ALLOCATED
                Start-Sleep -Seconds 4
                [Runtime.InteropServices.Marshal]::FreeHGlobal($buffer)
                """;
            var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(commitScript));
            await cmd.WriteAsync($"powershell.exe -NoProfile -EncodedCommand {encoded} & echo AL-COMMIT-CHILD-ENDED\r", timeout.Token);
            await WaitFor(cmd, frame => Lines(frame).Any(line => line.Trim() == "AL-COMMIT-ALLOCATED"));
            var allocatedCommit = measured.ReadResources().CurrentJobCommitBytes.Value;
            await WaitFor(cmd, frame => Lines(frame).Any(line => line.Trim() == "AL-COMMIT-CHILD-ENDED"));
            var restoredCommit = measured.ReadResources().CurrentJobCommitBytes.Value;
            Check(allocatedCommit > beforeUsage.CurrentJobCommitBytes.Value + 16 * 1024 * 1024 &&
                restoredCommit < allocatedCommit, "job commit rises with child allocation and falls after the child exits");
            Console.WriteLine($"PASS live job commit {beforeUsage.CurrentJobCommitBytes.Value}->{allocatedCommit}->{restoredCommit} bytes");
            Check(!SetCpu(measured, 0) && !SetCpu(measured, 4001) && ProcessTreeChecks.Unlimited(measured.ReadResources()),
                "invalid CPU limits rejected");
            // The job of this shell has never had a limit.
            Check(measured.TrySetLimits(TerminalJobLimits.None) && ProcessTreeChecks.Unlimited(measured.ReadResources()),
                "no limit can be set on a job without limits");
            Check(measured.TrySetLimits(TerminalJobLimits.None with { Processes = 32 }) && measured.ReadResources() is
                {
                    LocalProcesses.Value: 32, LocalCpuBasisPoints.State: ResourceReadingState.Unconfigured,
                    LocalMemoryBytes.State: ResourceReadingState.Unconfigured
                }, "one limit can be set alone");
            Check(measured.TrySetLimits(TerminalJobLimits.Economical), "limit a running job");
            var limited = measured.ReadResources();
            Check(limited.RequestedLimits == TerminalJobLimits.Economical &&
                limited.LocalCpuBasisPoints is { State: ResourceReadingState.Known, Value: 500 } &&
                limited.LocalMemoryBytes is { State: ResourceReadingState.Known, Value: 1073741824 } &&
                limited.LocalProcesses is { State: ResourceReadingState.Known, Value: 16 }, "requests and local job limits");
            Check(SetCpu(measured, 350), "lower live CMD CPU limit");
            var throttled = measured.ReadResources();
            Check(throttled.RequestedCpuBasisPoints.Value == 350 && throttled.LocalCpuBasisPoints.Value == 350 &&
                ProcessTreeChecks.Unlimited(powershell.ReadResources()) &&
                throttled.LocalMemoryBytes == limited.LocalMemoryBytes && throttled.LocalProcesses == limited.LocalProcesses,
                "live update affects only target CPU limit");
            Check(measured.TrySetLimits(TerminalJobLimits.None) && ProcessTreeChecks.Unlimited(measured.ReadResources()),
                "every limit of a running job can be removed");
            Check(measured.TrySetLimits(TerminalJobLimits.Economical with { CpuBasisPoints = 350 }) &&
                measured.ReadResources().LocalMemoryBytes == limited.LocalMemoryBytes &&
                measured.ReadResources().LocalProcesses == limited.LocalProcesses, "removed limits can be set again");

            timeout.CancelAfter(CheckLimits.Hang * 2);
            cmd.Resize(100, 30);
            var resized = cmd.Snapshot(first.Offset);
            Check(resized is { Columns: 100, Rows: 30, Gap: false } && resized.Offset > first.Offset, "resize");
            await cmd.WriteAsync("for /L %i in (1,1,1700) do @echo AL-FILL-0123456789012345678901234567890123456789-%i\r", timeout.Token);
            var advanced = await WaitFor(cmd, f => Contains(f, "AL-FILL-0123456789012345678901234567890123456789-1700"), first.Offset,
                // The shell writes these lines with the lowered CPU limit, so a busy machine needs longer.
                limit: CheckLimits.Hang * 2);
            Check(advanced.Gap && advanced.History.Length == 100 && advanced.CursorRow < advanced.Rows,
                "gap, history and cursor");
            Check(!cmd.Snapshot(advanced.Offset).Gap && !cmd.Snapshot(-1).Gap, "fresh cursors");
            var afterUsage = measured.ReadResources();
            Check(afterUsage.TotalCpuTime100ns.Value > beforeUsage.TotalCpuTime100ns.Value &&
                afterUsage.PeakJobMemoryBytes.Value >= beforeUsage.PeakJobMemoryBytes.Value &&
                SetCpu(measured, 1500) && measured.ReadResources().LocalCpuBasisPoints.Value == 1500 &&
                SetCpu(measured, 500) && measured.ReadResources().LocalCpuBasisPoints.Value == 500,
                "job counters grow with output and original limit can be restored");
            Console.WriteLine($"PASS job resource query and live CPU limit 500→350→1500→500; CPU time {beforeUsage.TotalCpuTime100ns.Value}->{afterUsage.TotalCpuTime100ns.Value} (100 ns), peak {afterUsage.PeakJobMemoryBytes.Value} bytes");
            Console.WriteLine($"PASS isolated shells and resize {first.Offset}->{resized.Offset}, history {advanced.History.Length}, gap at {advanced.Offset}");

            timeout.CancelAfter(CheckLimits.Hang);
            await powershell.WriteAsync("function prompt { 'AL-TEST> ' }\r", timeout.Token);
            await WaitFor(powershell, f => Lines(f).Any(line => line.TrimEnd() == "AL-TEST>"));
            await powershell.WriteAsync("'AL-'+'INTERRUPT-READY'; while ($true) { Start-Sleep -Seconds 1 }\r", timeout.Token);
            var beforeInterrupt = await WaitFor(powershell, f => Contains(f, "AL-INTERRUPT-READY"));
            await powershell.WriteAsync("\u0003", timeout.Token);
            await WaitFor(powershell, f => f.Offset > beforeInterrupt.Offset &&
                Lines(f).Length > f.CursorRow && Lines(f)[f.CursorRow].TrimEnd() == "AL-TEST>");
            await powershell.WriteAsync("'AL-'+'INTERRUPTED'\r", timeout.Token);
            await WaitFor(powershell, f => Contains(f, "AL-INTERRUPTED"));
            Console.WriteLine("PASS Ctrl+C interrupts the loop and the shell accepts fresh input");

            await cmd.DisposeAsync();
            await cmdProcess.WaitForExitAsync(timeout.Token);
            Check(cmd.HasExited && !powershell.HasExited && !cmd.DrainFailed && !powershell.DrainFailed, "explicit disposal");
            Check(!SetCpu(measured, 350) && measured.ReadResources().ActiveProcesses.State == ResourceReadingState.Unknown,
                "disposed job does not return stale accounting or accept CPU changes");
            Console.WriteLine("PASS disposing CMD ends its process while PowerShell stays alive");
        }
    }
}
