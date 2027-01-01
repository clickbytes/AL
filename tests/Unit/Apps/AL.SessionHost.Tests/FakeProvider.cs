using AL.Session.Contracts;

namespace AL.SessionHost.Tests;

internal sealed class FakeProvider : ITerminalProvider
{
    private readonly List<FakeTerminal> opened = [];
    internal IReadOnlyList<FakeTerminal> Opened { get { lock (opened) return opened.ToArray(); } }
    internal Func<CancellationToken, Task>? BeforeStart { get; set; }
    internal string? WorkingDirectory { get; private set; }
    /// <summary>While set, an SSH start gives this real terminal in place of a fake one.</summary>
    internal Func<int, int, CancellationToken, Task<ITerminalSession>>? RealSsh { get; set; }
    internal string? Executable { get; private set; }
    internal string[]? Arguments { get; private set; }
    internal TerminalLaunchContext? Context { get; private set; }
    public string[] Available() => ["fake"];
    public bool Supports(string shell) => shell is "fake" or "fake+profile" or "wsl" or "missing" or "start-fails";
    internal bool CustomShell { get; private set; }
    internal string? Shell { get; private set; }
    internal int ScrollbackLines { get; private set; }

    public async Task<ITerminalSession> StartAsync(string shell, int columns, int rows, CancellationToken ct, int scrollbackLines = TerminalHistoryPage.Capacity)
    {
        Shell = shell;
        ScrollbackLines = scrollbackLines;
        if (BeforeStart is { } beforeStart) await beforeStart(ct);
        if (shell == "missing") throw new FileNotFoundException();
        if (shell == "start-fails") throw new System.ComponentModel.Win32Exception(5);
        lock (opened)
        {
            var terminal = new FakeTerminal(opened.Count + 1);
            opened.Add(terminal);
            return terminal;
        }
    }

    public Task<ITerminalSession> StartInFolderAsync(string shell, string workingDirectory, int columns, int rows,
        CancellationToken ct, int scrollbackLines = TerminalHistoryPage.Capacity)
    {
        WorkingDirectory = workingDirectory;
        return StartAsync(shell, columns, rows, ct, scrollbackLines);
    }

    public Task<ITerminalSession> StartAgentAsync(string executable, string[] arguments, string workingDirectory,
        TerminalLaunchContext context, int columns, int rows, CancellationToken ct, int scrollbackLines = TerminalHistoryPage.Capacity)
    {
        Context = context;
        return StartCommandAsync(executable, arguments, workingDirectory, columns, rows, ct, scrollbackLines);
    }

    public Task<ITerminalSession> StartProfileShellAsync(string shell, string? workingDirectory,
        TerminalLaunchContext context, int columns, int rows, CancellationToken ct, int scrollbackLines = TerminalHistoryPage.Capacity)
    {
        Context = context;
        WorkingDirectory = workingDirectory;
        return StartAsync(shell, columns, rows, ct, scrollbackLines);
    }

    public Task<ITerminalSession> StartCustomShellAsync(string executable, string[] arguments, string workingDirectory,
        int columns, int rows, CancellationToken ct, int scrollbackLines = TerminalHistoryPage.Capacity)
    {
        CustomShell = true;
        return StartCommandAsync(executable, arguments, workingDirectory, columns, rows, ct, scrollbackLines);
    }

    public Task<ITerminalSession> StartSshAsync(string executable, string[] arguments, string workingDirectory,
        int columns, int rows, CancellationToken ct, int scrollbackLines = TerminalHistoryPage.Capacity) =>
        RealSsh?.Invoke(columns, rows, ct) ??
        StartCommandAsync(executable, arguments, workingDirectory, columns, rows, ct, scrollbackLines);

    public Task<ITerminalSession> StartCommandAsync(string executable, string[] arguments, string workingDirectory,
        int columns, int rows, CancellationToken ct, int scrollbackLines = TerminalHistoryPage.Capacity)
    {
        Executable = executable;
        Arguments = arguments;
        WorkingDirectory = workingDirectory;
        return StartAsync("fake", columns, rows, ct, scrollbackLines);
    }
}

internal sealed class FakeTerminal(int pid) : ITerminalSession, ITerminalHistory
{
    public TerminalHistoryPage ReadPage(long offset, int before, int count) =>
        new(offset, 101, 0, ["界"], false);
    internal TaskCompletionSource Blocked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal TaskCompletionSource Waiting { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal TaskCompletionSource Feed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int disposals;
    internal int Disposals => Volatile.Read(ref disposals);
    internal Func<Task>? FinishDisposal { get; set; }
    internal int Effects { get; private set; }
    public int ProcessId => pid;
    public long StartedUtcTicks => pid;
    public long Offset => 0;
    internal bool ProcessExited { get; set; }
    public int? ExitCode { get; set; }
    public bool HasExited => ProcessExited || Disposals > 0;
    public bool? IsIdle { get; set; }
    public bool DrainFailed { get; set; }
    public Task ChangedAfterAsync(long offset)
    {
        Waiting.TrySetResult();
        return Feed.Task;
    }

    public TerminalFrame? LastFrame => Disposals > 0 && !DrainFailed ? Snapshot(-1) : null;

    public TerminalFrame Snapshot(long after) =>
        DrainFailed ? throw new IOException() : new(0, 80, 24, 0, 0, true, false, false, [], [], BracketedPaste: Bracketed);

    internal bool Bracketed { get; set; }
    /// <summary>The program reads nothing until the time for the write is over.</summary>
    internal bool Refuse { get; set; }
    internal List<string> Written { get; } = [];
    /// <summary>What a write, a resize or a read of the prompts throws.</summary>
    internal Exception? Failure { get; set; }

    /// <summary>Holds a write until the test lets it go.</summary>
    internal Func<Task>? BeforeWrite { get; set; }
    public async Task WriteAsync(string text, CancellationToken ct)
    {
        if (BeforeWrite is { } hold) await hold();
        Written.Add(text);
        if (Failure is { } failure) throw failure;
        if (Refuse) throw new OperationCanceledException();
        if (text is "block" or "hold")
        {
            Blocked.TrySetResult();
            if (text == "hold") await Feed.Task.WaitAsync(ct);
            else await Task.Delay(Timeout.Infinite, ct);
        }
        Effects++;
    }

    private TerminalJobLimits limits = TerminalJobLimits.Economical;
    internal int CpuWrites { get; private set; }
    internal int CpuCeiling { get; set; } = TerminalResourceSnapshot.CpuPolicyMaxBasisPoints;
    internal bool RefuseCpu { get; set; }
    public TerminalResourceSnapshot ReadResources() => TerminalResourceSnapshot.Unsupported with
    {
        RequestedCpuBasisPoints = Limit(limits.CpuBasisPoints), LocalCpuBasisPoints = Limit(limits.CpuBasisPoints),
        RequestedMemoryBytes = Limit(limits.MemoryBytes), LocalMemoryBytes = Limit(limits.MemoryBytes),
        RequestedProcesses = Limit(limits.Processes), LocalProcesses = Limit(limits.Processes)
    };

    private static ResourceReading<T> Limit<T>(T? value) where T : struct =>
        new(value is null ? ResourceReadingState.Unconfigured : ResourceReadingState.Known, value);

    public bool TrySetLimits(TerminalJobLimits changed)
    {
        CpuWrites++;
        if (RefuseCpu || changed.CpuBasisPoints > CpuCeiling) return false;
        limits = changed;
        return true;
    }

    public void Resize(int columns, int rows)
    {
        if (Failure is { } failure) throw failure;
        Effects++;
    }

    internal ProgramReport? Program { get; set; }
    internal TerminalSignals Signals { get; set; } = TerminalSignals.None;
    internal string? Title { get; set; }
    public ProgramReport? ReadProgram() => HasExited ? null : Program;
    public string? ReadTitle() => HasExited ? null : Title;
    public TerminalSignals ReadSignals() => Signals;
    internal TerminalPrompts Prompts { get; set; } = TerminalPrompts.None;
    public TerminalPrompts ReadPrompts() => Failure is { } failure ? throw failure : Prompts;

    internal Func<Task>? BeforeStopPrograms { get; set; }
    public async Task StopProgramsAsync()
    {
        if (BeforeStopPrograms is { } beforeStop) await beforeStop();
        ProcessExited = true;
    }

    public async ValueTask DisposeAsync()
    {
        Interlocked.Increment(ref disposals);
        if (FinishDisposal is { } finish) await finish();
        if (DrainFailed) throw new IOException("injected_drain_failure");
    }
}
