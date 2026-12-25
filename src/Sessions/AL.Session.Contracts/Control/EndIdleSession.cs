using global::Modules;

namespace AL.Session.Contracts;

// The host asks again as it ends the terminal, so that a program started since the last answer is not ended with it.
[Operation("al.session.close.idle", 1, "End a terminal only while no program runs in its shell.", TimeoutMs = 15000)]
public sealed record EndIdleSession(Guid SessionId, long Epoch) : ICommand<SessionAcknowledgement>;
