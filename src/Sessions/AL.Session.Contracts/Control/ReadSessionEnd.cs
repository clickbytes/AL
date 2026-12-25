using global::Modules;

namespace AL.Session.Contracts;

[Operation("al.session.terminal.end", 1, "Read how a terminal that the host no longer keeps came to its end.", TimeoutMs = 15000)]
public sealed record ReadSessionEnd(Guid SessionId) : IQuery<SessionEndAnswer>;
