namespace AL.Session.Contracts;

public sealed record SessionInfo(Guid Id, string Shell, int ProcessId, long StartedUtcTicks,
    long Epoch, bool CanWrite, bool Exited,
    // How often the terminal rang its bell since it started.
    long Bells = 0);

public sealed record View(SessionInfo Session, TerminalFrame? Frame, TerminalSignals? Signals = null);

/// <summary>What the host still knows about a terminal that has ended.</summary>
/// <param name="Shell">The shell or the agent that ran, as <see cref="SessionInfo.Shell"/> named it.</param>
/// <param name="ExitCode">None when AL ended the terminal or its process could not be read any more.</param>
/// <param name="Frame">The last screen, absent for the same reasons as the exit code.</param>
public sealed record SessionEnd(Guid Session, string Shell, SessionEndReason Reason, int? ExitCode, long RanMilliseconds,
    TerminalFrame? Frame);

/// <summary>No end means that the terminal still runs, or that the host does not remember it.</summary>
public sealed record SessionEndAnswer(SessionEnd? End);
