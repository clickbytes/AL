using System.Collections.Concurrent;
using AL.Session.Contracts;
using AL.Session.Transport;
using AL.Terminal;

namespace AL.SessionHost.Tests;

/// <summary>What the host does while the programs of one terminal are still stopping.</summary>
internal static class StoppingChecks
{
    internal static async Task RunAsync()
    {
        await StopThatNeverEndsAsync();
        await ShellEndsBeforeItsCloseAsync();
        Console.WriteLine("PASS a stop that never ends fails in time, and a closed terminal frees its place at once");
    }

    private static async Task StopThatNeverEndsAsync()
    {
        // Only ends a check that hangs. The stop is given about five seconds, and the console as long again.
        using var limit = new CancellationTokenSource(CheckLimits.Hang);
        var ct = limit.Token;
        var stuck = new StuckProcess();
        var provider = new FakeProvider
        {
            RealSsh = (columns, rows, _) => Task.FromResult<ITerminalSession>(new TerminalSession(columns, rows, stuck.Start))
        };
        var host = new Host(provider, ct);
        var session = (await host.OpenAsync(host.NewSsh())).Info!;

        var closing = host.CloseAsync(session);
        await stuck.Stopping.Task.WaitAsync(ct);
        var other = (await host.OpenAsync(host.New("create"))).Info!;
        Check((await host.CloseAsync(other)).Error is null, "another terminal opens and closes meanwhile");
        var exited = (await host.OpenAsync(host.New("create"))).Info!;
        provider.Opened[^1].ProcessExited = true;
        // The shell of the stuck terminal has ended too, so this round of the reaper takes both.
        var reaping = host.Directory.ReapAsync();

        var reply = await closing.WaitAsync(ct);
        Check(reply.Error == SessionErrorCodes.HostFailure, $"the close reports a failure: {reply.Error}");
        await reaping.WaitAsync(ct);
        var answer = await host.OpenAsync(host.New("terminal.end", exited with { Epoch = 0 }));
        Check(!host.Directory.ActiveSessions.Any() && answer.End?.End is { Reason: SessionEndReason.Exited },
            "the reaper went on and recorded the other terminal");
        await host.Directory.ReapAsync(all: true).WaitAsync(ct);
        var domains = await host.OpenAsync(host.New("domains"));
        Check(stuck.Disposed && host.Directory.Empty && domains.RootReservedSlots == 0,
            "the job is closed, the place is free and the host can stop");
    }

    // The shell ends while the close still waits for the rest, and the reaper takes the terminal first.
    private static async Task ShellEndsBeforeItsCloseAsync()
    {
        using var limit = new CancellationTokenSource(CheckLimits.Hang);
        var ct = limit.Token;
        var provider = new FakeProvider();
        var host = new Host(provider, ct);
        var ends = new Ends();
        await using var dispatcher = new SessionEventDispatcher(host.Directory.Events, ends);
        dispatcher.Start();
        var sessions = new List<SessionInfo>();
        while (sessions.Count < 32) sessions.Add((await host.OpenAsync(host.New("create"))).Info!);

        var stopping = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var console = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var terminal = provider.Opened[0];
        var owned = host.Directory.ActiveSessions.Single(entry => entry.Id == sessions[0].Id);
        terminal.BeforeStopPrograms = async () =>
        {
            terminal.ProcessExited = true;
            stopping.SetResult();
            await stopped.Task;
        };
        terminal.FinishDisposal = () => console.Task;
        var closing = host.CloseAsync(sessions[0]);
        await stopping.Task.WaitAsync(ct);
        // The entry leaves before this returns; the rest of the removal waits for the close.
        var reaping = host.Directory.ReapAsync();
        stopped.SetResult();
        Check((await closing).Error is null, "the close succeeds");
        var next = await host.OpenAsync(host.New("create"));
        Check(next.Error is null, $"the place is free as soon as the programs have stopped: {next.Error}");
        // The reaper now waits for the console, and the close must not take that for programs that still run.
        while (!owned.CleanupFailed) await Task.Delay(5, ct);
        Check(owned.ProgramsStopped, "the programs count as stopped while the console is still being ended");

        foreach (var session in sessions.Skip(1).Append(next.Info!))
            Check((await host.CloseAsync(session)).Error is null, "the other terminals close");
        Check(!host.Directory.Empty, "the host does not count as empty while a console is still being ended");
        console.SetResult();
        await reaping.WaitAsync(ct);
        await host.Directory.ReapAsync(all: true).WaitAsync(ct);
        Check(host.Directory.Empty, "and it does afterwards");
        SessionEnded? ended;
        while (!ends.Seen.TryGetValue(sessions[0].Id, out ended)) await Task.Delay(5, ct);
        Check(!ended.CleanupFailed, "a place that was released twice is no failed cleanup");
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }

    /// <summary>One window that talks to one host.</summary>
    private sealed class Host(FakeProvider provider, CancellationToken ct)
    {
        private readonly Guid client = Guid.NewGuid(), generation = Guid.NewGuid();
        internal SessionDirectory Directory { get; } = new(provider, sshExecutable: () => @"C:\fixture\ssh.exe");

        internal Request New(string op, SessionInfo? session = null)
        {
            var request = new Request(op, Guid.NewGuid(), generation, client, session?.Id ?? default, session?.Epoch ?? 0);
            return op == "create" ? request with { Text = "fake", Columns = 80, Rows = 24 } : request;
        }

        internal Request NewSsh() => New("create.ssh") with { Columns = 80, Rows = 24, Ssh = new("jumpbox") };

        internal Task<Reply> OpenAsync(Request request) =>
            Directory.HandleAsync(request, new(request.RequestId, generation, client), false, ct);

        internal Task<Reply> CloseAsync(SessionInfo session) => OpenAsync(New("close", session));
    }

    private sealed class Ends : ISessionSubscriber
    {
        internal ConcurrentDictionary<Guid, SessionEnded> Seen { get; } = new();
        public Task ReplaceAsync(SessionEventSnapshot snapshot, CancellationToken ct) => Task.CompletedTask;

        public Task OnAsync(SessionEvent message, CancellationToken ct)
        {
            if (message is SessionEnded ended) Seen[ended.Stamp.SessionId] = ended;
            return Task.CompletedTask;
        }
    }

    /// <summary>A terminal process that Windows cannot end: its stop never ends, and neither does its console.</summary>
    private sealed class StuckProcess : ITerminalProcess
    {
        private readonly TaskCompletionSource never = new();
        internal TaskCompletionSource Stopping { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool Disposed { get; private set; }
        public int ProcessId => 1;
        public long StartedUtcTicks => 1;
        public bool HasExited { get; private set; }
        public int? ExitCode => null;
        public int? ProcessCount => 1;
        public Task Drain => never.Task;

        internal ITerminalProcess Start(Action<Stream> drain) => this;

        public Task StopProgramsAsync(CancellationToken ct)
        {
            // The shell has ended, and something that it started has not.
            HasExited = true;
            Stopping.TrySetResult();
            return never.Task;
        }

        public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken ct) => ValueTask.CompletedTask;
        public void Resize(int columns, int rows) { }
        public bool TrySetLimits(TerminalJobLimits limits) => false;
        public TerminalResourceSnapshot ReadResources(bool available) => TerminalResourceSnapshot.Unsupported;

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return new(never.Task);
        }
    }
}
