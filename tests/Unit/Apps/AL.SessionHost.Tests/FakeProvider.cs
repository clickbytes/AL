using AL.Session.Contracts;

namespace AL.SessionHost.Tests;

internal sealed class FakeProvider : ITerminalProvider
{
    internal List<FakeTerminal> Opened { get; } = [];
    internal string? WorkingDirectory { get; private set; }
    public string[] Available() => ["fake"];
    public bool Supports(string shell) => shell is "fake" or "missing" or "start-fails";

    public Task<ITerminalSession> StartAsync(string shell, int columns, int rows, CancellationToken ct)
    {
        if (shell == "missing") throw new FileNotFoundException();
        if (shell == "start-fails") throw new System.ComponentModel.Win32Exception(5);
        var terminal = new FakeTerminal(Opened.Count + 1);
        Opened.Add(terminal);
        return Task.FromResult<ITerminalSession>(terminal);
    }

    public Task<ITerminalSession> StartInFolderAsync(string shell, string workingDirectory, int columns, int rows,
        CancellationToken ct)
    {
        WorkingDirectory = workingDirectory;
        return StartAsync(shell, columns, rows, ct);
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

    private int cpuLimit = TerminalResourceSnapshot.CpuPolicyMaxBasisPoints;
    public TerminalResourceSnapshot ReadResources() => TerminalResourceSnapshot.Unsupported with
    {
        RequestedCpuBasisPoints = ResourceReading<int>.Known(cpuLimit),
        LocalCpuBasisPoints = ResourceReading<int>.Known(cpuLimit)
    };

    public bool TrySetCpuLimit(int basisPoints)
    {
        if (basisPoints is < 1 or > TerminalResourceSnapshot.CpuPolicyMaxBasisPoints) return false;
        cpuLimit = basisPoints;
        return true;
    }

    public void Resize(int columns, int rows) => Effects++;

    public ValueTask DisposeAsync()
    {
        Disposals++;
        if (DrainFailed) throw new IOException("injected_drain_failure");
        return ValueTask.CompletedTask;
    }
}
