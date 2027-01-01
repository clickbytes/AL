using AL.Session.Contracts;

namespace AL.Terminal;

// The session serializes input, resize, resource changes and shutdown.
// The provider starts draining output before launch and releases the process tree.
internal interface ITerminalProcess : IAsyncDisposable
{
    int ProcessId { get; }
    long StartedUtcTicks { get; }
    bool HasExited { get; }
    int? ExitCode { get; }
    /// <summary>The number of running processes, or null when it is not known.</summary>
    int? ProcessCount { get; }
    Task Drain { get; }
    /// <summary>Ends the processes and waits until they are gone, for as long as the caller waits.</summary>
    Task StopProgramsAsync(CancellationToken ct);
    ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken ct);
    void Resize(int columns, int rows);
    bool TrySetLimits(TerminalJobLimits limits);
    TerminalResourceSnapshot ReadResources(bool available);
}
