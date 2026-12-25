using global::Modules;

namespace AL.Session.Contracts;

[Operation("al.session.terminal.idle", 1, "Read whether no program runs in the shell of a terminal.", TimeoutMs = 15000)]
public sealed record ReadSessionIdle(Guid SessionId) : IQuery<SessionIdle>;

/// <param name="Idle">Null when the host cannot tell, which must never be read as idle.</param>
public sealed record SessionIdle(bool? Idle);
