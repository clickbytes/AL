using AL.Session.Contracts;

namespace AL.SessionHost.Tests;

internal sealed class FakeProvider : ITerminalProvider
{
    internal List<FakeTerminal> Opened { get; } = [];
    public string[] Available() => ["fake"];
    public bool Supports(string shell) => shell is "fake" or "missing";

    public Task<ITerminalSession> StartAsync(string shell, int columns, int rows, CancellationToken ct)
    {
        if (shell == "missing") throw new FileNotFoundException();
        var terminal = new FakeTerminal(Opened.Count + 1);
        Opened.Add(terminal);
        return Task.FromResult<ITerminalSession>(terminal);
    }
}

internal sealed class FakeTerminal(int pid) : ITerminalSession
{
    internal TaskCompletionSource Blocked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal TaskCompletionSource Waiting { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal TaskCompletionSource Feed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal int Disposals { get; private set; }
    internal int Effects { get; private set; }
    public int ProcessId => pid;
    public long StartedUtcTicks => pid;
    public long Offset => 0;
    public bool HasExited => Disposals > 0;
    public bool DrainFailed { get; set; }
    public Task ChangedAfterAsync(long offset)
    {
        Waiting.TrySetResult();
        return Feed.Task;
    }

    public TerminalFrame Snapshot(long after) =>
        DrainFailed ? throw new IOException() : new(0, 80, 24, 0, 0, true, false, false, [], []);

    public async Task WriteAsync(string text, CancellationToken ct)
    {
        if (text == "block")
        {
            Blocked.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
        }
        Effects++;
    }

    public void Resize(int columns, int rows) => Effects++;

    public ValueTask DisposeAsync()
    {
        Disposals++;
        if (DrainFailed) throw new IOException("injected_drain_failure");
        return ValueTask.CompletedTask;
    }
}
