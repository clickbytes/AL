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
    Task Drain { get; }
    ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken ct);
    void Resize(int columns, int rows);
    bool TrySetCpuLimit(int basisPoints);
    TerminalResourceSnapshot ReadResources(bool available);
}
