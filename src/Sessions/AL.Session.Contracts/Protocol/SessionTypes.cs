namespace AL.Session.Contracts;

public sealed record SessionInfo(Guid Id, string Shell, int ProcessId, long StartedUtcTicks,
    long Epoch, bool CanWrite, bool Exited);

public sealed record View(SessionInfo Session, TerminalFrame? Frame, string? EndReason = null,
    TerminalSignals? Signals = null);
