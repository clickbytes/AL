using global::Modules;

namespace AL.Session.Contracts;

// Local host notifications only. None of these payloads authorize a command.
public readonly record struct SessionStamp(Guid Generation, Guid SessionId, long Sequence, long Epoch);

public abstract record SessionEvent(SessionStamp Stamp) : IEvent;
public sealed record SessionCreated(SessionStamp Stamp) : SessionEvent(Stamp);
public sealed record SessionAttached(SessionStamp Stamp) : SessionEvent(Stamp);
public sealed record SessionDetached(SessionStamp Stamp) : SessionEvent(Stamp);
public sealed record WriterChanged(SessionStamp Stamp, bool Occupied) : SessionEvent(Stamp);
public sealed record LimitsChanged(SessionStamp Stamp, TerminalJobLimits Limits) : SessionEvent(Stamp);
public enum SessionEndReason { Closed, Exited, DrainFailure, Shutdown }
public sealed record SessionEnded(SessionStamp Stamp, SessionEndReason Reason, bool CleanupFailed) : SessionEvent(Stamp);
