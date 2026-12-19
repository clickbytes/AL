namespace AL.Session.Contracts;

public interface ITerminalSession : IAsyncDisposable
{
    int ProcessId { get; }
    long StartedUtcTicks { get; }
    long Offset { get; }
    bool HasExited { get; }
    bool DrainFailed { get; }
    Task ChangedAfterAsync(long offset);
    TerminalFrame Snapshot(long after);
    Task WriteAsync(string text, CancellationToken ct);
    void Resize(int columns, int rows);
}

public interface ITerminalProvider
{
    string[] Available();
    bool Supports(string shell);
    Task<ITerminalSession> StartAsync(string shell, int columns, int rows, CancellationToken ct);
}
