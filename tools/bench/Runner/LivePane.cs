using System.Diagnostics;
using AL.Session.Client;

namespace AL.Bench;

/// <summary>One writer with a dedicated pair of data and control lanes, as for independent attached panes.</summary>
internal sealed class LivePane(SessionClient client, HostTerminal terminal, double readyMs) : IAsyncDisposable
{
    internal int ShellProcessId => terminal.ShellProcessId;

    internal static async Task<LivePane> OpenAsync(int host, CancellationToken ct)
    {
        var start = Stopwatch.GetTimestamp();
        var client = await SessionClient.OpenAsync(ct);
        HostTerminal? terminal = null;
        try
        {
            if (client.OwnerProcessId != host) throw new InvalidOperationException("The benchmark host changed.");
            terminal = await HostTerminal.OpenAsync(client, Environment.CurrentDirectory, ct);
            await terminal.SendAsync($"echo {Measurement.Typed(Measurement.Ready)}\r", ct);
            await terminal.WaitForAsync([Measurement.Ready], ct);
            return new(client, terminal, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }
        catch
        {
            try { if (terminal is not null) await terminal.DisposeAsync(); }
            finally { await client.DisposeAsync(); }
            throw;
        }
    }

    // Let prompt redraws finish and warm each data lane before the first process snapshot.
    internal async Task SettleAsync(CancellationToken ct)
    {
        while (await terminal.ReadAsync(ct) is not null) { }
    }

    internal async Task<PaneSample> SampleAsync(string name, int index, long start, CancellationToken ct)
    {
        terminal.Counting = true;
        if (name.StartsWith("idle-", StringComparison.Ordinal))
        {
            // Each read returns either a frame or the host's idle timeout.
            while (Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(3))
                await terminal.ReadAsync(ct);
            return Result([]);
        }

        var (lines, periodMs) = name switch
        {
            "agents-16" => (4, 250),
            "focus-32" when index == 0 => (0, 100),
            "focus-32" => (16, 500),
            "output-8" => (16, 100),
            _ => throw new ArgumentOutOfRangeException(nameof(name))
        };
        // A fixed amount of work with a common clock. A late command still has to finish.
        var samples = new List<double>();
        for (var due = 0; due < 3000; due += periodMs)
        {
            var wait = TimeSpan.FromMilliseconds(due) - Stopwatch.GetElapsedTime(start);
            if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
            var marker = $"ALBENCH-END-{samples.Count:D4}";
            var batch = lines == 0 ? "" :
                $"(for /L %n in (1,1,{lines}) do @echo worker-{index} step-{due} line-%n) && ";
            var command = $"{batch}echo {Measurement.Typed(marker)} || echo {Measurement.Typed(Measurement.Failed)}\r";
            var sent = Stopwatch.GetTimestamp();
            await terminal.SendAsync(command, ct);
            if (await terminal.WaitForAsync([marker, Measurement.Failed], ct) != marker)
                throw new InvalidOperationException("A synthetic command failed.");
            samples.Add(Stopwatch.GetElapsedTime(sent).TotalMilliseconds);
        }
        return Result(samples);
    }

    private PaneSample Result(List<double> samples) =>
        new(readyMs, terminal.Reads, terminal.Frames, terminal.ScreenTextBytes, samples);

    public async ValueTask DisposeAsync()
    {
        try { await terminal.DisposeAsync(); }
        finally { await client.DisposeAsync(); }
    }
}

internal sealed record PaneSample(double ReadyMs, int Reads, int Frames, long ScreenTextBytes,
    List<double> WriteToFrameMs);
