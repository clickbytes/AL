namespace AL.Session.Contracts;

public interface ITerminalSession : IAsyncDisposable
{
    int ProcessId { get; }
    long StartedUtcTicks { get; }
    long Offset { get; }
    bool HasExited { get; }
    /// <summary>True when the shell that AL started runs no program. Null when that cannot be told.</summary>
    bool? IsIdle => null;
    int? ExitCode => null;
    bool DrainFailed { get; }
    /// <summary>Stops the shell and its programs. Disposal can still be draining their console output.</summary>
    Task StopProgramsAsync();
    Task ChangedAfterAsync(long offset);
    TerminalFrame Snapshot(long after);
    /// <summary>
    /// The screen as the program left it. Null until the terminal is disposed, which drains what the program wrote last,
    /// and when its output failed.
    /// </summary>
    TerminalFrame? LastFrame => null;
    Task WriteAsync(string text, CancellationToken ct);
    void Resize(int columns, int rows);
    TerminalResourceSnapshot ReadResources() => TerminalResourceSnapshot.Unsupported;
    bool TrySetLimits(TerminalJobLimits limits) => false;
    ProgramReport? ReadProgram() => null;
    /// <summary>What the program set as its title. Any program can set any text.</summary>
    string? ReadTitle() => null;
    TerminalSignals ReadSignals() => TerminalSignals.None;
    TerminalPrompts ReadPrompts() => TerminalPrompts.None;
    /// <summary>How often the terminal rang its bell.</summary>
    long Bells => 0;
}

public interface ITerminalProvider
{
    string[] Available();
    bool Supports(string shell);
    Task<ITerminalSession> StartAsync(string shell, int columns, int rows, CancellationToken ct,
        int scrollbackLines = TerminalHistoryPage.Capacity);
    Task<ITerminalSession> StartInFolderAsync(string shell, string workingDirectory, int columns, int rows,
        CancellationToken ct, int scrollbackLines = TerminalHistoryPage.Capacity) => throw new NotSupportedException("working_directory_unavailable");
    Task<ITerminalSession> StartCommandAsync(string executable, string[] arguments, string workingDirectory,
        int columns, int rows, CancellationToken ct,
        int scrollbackLines = TerminalHistoryPage.Capacity) => throw new NotSupportedException("cli_unavailable");
    /// <summary>The executable that the user chose as a shell, with the environment and job limits of a shell.</summary>
    Task<ITerminalSession> StartCustomShellAsync(string executable, string[] arguments, string workingDirectory,
        int columns, int rows, CancellationToken ct,
        int scrollbackLines = TerminalHistoryPage.Capacity) => throw new NotSupportedException("cli_unavailable");
    Task<ITerminalSession> StartSshAsync(string executable, string[] arguments, string workingDirectory,
        int columns, int rows, CancellationToken ct,
        int scrollbackLines = TerminalHistoryPage.Capacity) => throw new NotSupportedException("cli_unavailable");
    Task<ITerminalSession> StartAgentAsync(string executable, string[] arguments, string workingDirectory,
        TerminalLaunchContext context, int columns, int rows, CancellationToken ct,
        int scrollbackLines = TerminalHistoryPage.Capacity) =>
        throw new NotSupportedException("cli_unavailable");
    Task<ITerminalSession> StartProfileShellAsync(string shell, string? workingDirectory, TerminalLaunchContext context,
        int columns, int rows, CancellationToken ct,
        int scrollbackLines = TerminalHistoryPage.Capacity) => throw new NotSupportedException("cli_unavailable");
}

public interface IExtensionTerminalProvider
{
    Task<ITerminalSession> StartExtensionSessionAsync(string executable, string capabilityId, string workingDirectory,
        int cpuBasisPoints, long memoryBytes, int processes, int columns, int rows, CancellationToken ct,
        int scrollbackLines = TerminalHistoryPage.Capacity);
}
