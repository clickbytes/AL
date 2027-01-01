using AL.Session.Contracts;
using AL.Terminal;

/// <summary>How the checks of real shells read their screens and wait for them.</summary>
internal static class TerminalHelpers
{
    internal static string[] Lines(TerminalFrame frame) =>
        frame.Runs.GroupBy(run => run.Row).Select(row => string.Concat(row.Select(run => run.Text))).ToArray();

    internal static bool Contains(TerminalFrame frame, string token) =>
        Lines(frame).Any(line => line.Contains(token, StringComparison.Ordinal));

    // The limit only ends a check that hangs. A busy computer can hold up the start of a process for many seconds.
    internal static async Task<TerminalFrame> WaitFor(ITerminalSession terminal, Func<TerminalFrame, bool> condition,
        long after = -1, TimeSpan? limit = null)
    {
        using var timeout = new CancellationTokenSource(limit ?? CheckLimits.Hang);
        TerminalFrame frame;
        try
        {
            do
            {
                frame = terminal.Snapshot(after);
                if (condition(frame))
                    return frame;
                await Task.Delay(20, timeout.Token);
            }
            while (!terminal.HasExited);
        }
        catch (OperationCanceledException)
        {
            var screen = Lines(terminal.Snapshot(after)).Where(line => !string.IsNullOrWhiteSpace(line));
            throw new TimeoutException($"Shell output did not arrive. {string.Join(" | ", screen)}");
        }
        throw new InvalidOperationException("Shell exited.");
    }

    internal static bool SetCpu(ITerminalSession terminal, int basisPoints) =>
        terminal.TrySetLimits(terminal.ReadResources().RequestedLimits with { CpuBasisPoints = basisPoints });

    internal static async Task<int> StartChildAsync(TerminalSession terminal, CancellationToken ct)
    {
        await terminal.WriteAsync(
            "$p=Start-Process -FilePath $env:ComSpec -ArgumentList '/d','/q','/k' -PassThru; 'AL-CHILD:'+$p.Id\r", ct);
        int childId = 0;
        await WaitFor(terminal, frame => Lines(frame).Any(line =>
        {
            var trimmed = line.Trim();
            return trimmed.StartsWith("AL-CHILD:", StringComparison.Ordinal) &&
                int.TryParse(trimmed["AL-CHILD:".Length..], out childId);
        }));
        return childId;
    }

    internal static void Check(bool success, string scenario)
    {
        if (!success)
            throw new InvalidOperationException(scenario);
    }
}
