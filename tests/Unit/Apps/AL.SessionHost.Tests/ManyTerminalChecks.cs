using System.Diagnostics;
using AL.Session.Contracts;
using AL.Session.Transport;
using AL.SessionHost;

namespace AL.SessionHost.Tests;

/// <summary>As many terminals as the host takes, each one a real shell.</summary>
internal static class ManyTerminalChecks
{
    /// <summary>Run alone, so that the memory of this process is that of the host and its terminals.</summary>
    internal const string Alone = "many-terminals";
    private const int Terminals = 32;

    internal static async Task RunAsync()
    {
        // Only ends a check that hangs. It does not measure speed.
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var ct = limit.Token;
        var directory = new SessionDirectory(new AL.Terminal.WindowsTerminalProvider());
        var client = Guid.NewGuid();
        var generation = Guid.NewGuid();
        Request New(string op, Guid id = default, long epoch = 0) => new(op, Guid.NewGuid(), generation, client, id, epoch);
        Request Create() => New("create") with { Text = "cmd", Columns = 120, Rows = 30 };
        Task<Reply> Send(Request request) => directory.HandleAsync(request,
            new(request.RequestId, generation, client), request.Op == "read", ct);

        var before = Memory();
        var watch = Stopwatch.StartNew();
        var sessions = new List<SessionInfo>();
        var shells = new List<Process>();
        try
        {
            while (sessions.Count < Terminals)
            {
                var reply = await Send(Create());
                Check(reply is { Error: null, Info: not null }, $"terminal {sessions.Count + 1} starts: {reply.Error}");
                sessions.Add(reply.Info!);
                var shell = Process.GetProcessById(reply.Info!.ProcessId);
                _ = shell.Handle;
                shells.Add(shell);
            }
            var started = watch.Elapsed;
            Check((await Send(Create())).Error == SessionErrorCodes.SessionLimit, "the 33rd terminal is refused");

            for (var i = 0; i < Terminals; i++)
            {
                // The shell drops the caret, so the line that was typed does not look like the answer.
                var written = await Send(New("write", sessions[i].Id, sessions[i].Epoch) with { Text = $"echo AL^-{i}-\r" });
                Check(written.Error is null, $"terminal {i + 1} takes input: {written.Error}");
            }
            for (var i = 0; i < Terminals; i++)
                while ((await Send(New("read", sessions[i].Id) with { After = -1 })).Frame?.Runs
                    .Any(run => run.Text.Contains($"AL-{i}-", StringComparison.Ordinal)) != true)
                    await Task.Delay(20, ct);
            var answered = watch.Elapsed;
            var full = Memory();

            foreach (var session in sessions)
                Check((await Send(New("close", session.Id, session.Epoch))).Error is null, "a terminal closes");
            Check(shells.All(shell => shell.HasExited), "a closed terminal has no shell left");
            await directory.ReapAsync(all: true);
            var domains = await Send(New("domains"));
            Check(directory.Empty && domains.RootReservedSlots == 0, "every place is free again");
            Console.WriteLine($"PASS {Terminals} cmd terminals: started in {started.TotalSeconds:0.0} s, answered after " +
                $"{answered.TotalSeconds:0.0} s, closed after {watch.Elapsed.TotalSeconds:0.0} s; the 33rd was refused");
            Console.WriteLine($"     this process with them: private {full.Private} MiB (+{full.Private - before.Private}), " +
                $"working set {full.WorkingSet} MiB (+{full.WorkingSet - before.WorkingSet})");
        }
        finally
        {
            await directory.ReapAsync(all: true);
            foreach (var shell in shells) shell.Dispose();
        }
    }

    private static (long Private, long WorkingSet) Memory()
    {
        using var self = Process.GetCurrentProcess();
        return (self.PrivateMemorySize64 >> 20, self.WorkingSet64 >> 20);
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
