using global::Modules;

namespace AL.Session.Contracts;

// Identity and generation are carried by the paired connection, never by a caller-supplied message.
[Operation("al.session.list", 1, "List live terminals for the connected client.", TimeoutMs = 15000)]
public sealed record ListSessions : IQuery<SessionInfo[]>;

[Operation("al.session.attach", 1, "Join a terminal without changing its writer.", TimeoutMs = 15000)]
public sealed record AttachSession(Guid SessionId) : ICommand<SessionInfo>;

[Operation("al.session.take", 1, "Transfer the current writer lease.", TimeoutMs = 15000)]
public sealed record TakeSession(Guid SessionId, long Epoch) : ICommand<SessionInfo>;

[Operation("al.session.claim", 1, "Claim a terminal only if its writer lease is free.", TimeoutMs = 15000)]
public sealed record ClaimSession(Guid SessionId, long Epoch) : ICommand<SessionInfo>;

[Operation("al.session.detach", 1, "Leave the terminal without ending it.", TimeoutMs = 15000)]
public sealed record DetachSession(Guid SessionId) : ICommand<SessionAcknowledgement>;

[Operation("al.session.close", 1, "End a terminal using its current writer lease.", TimeoutMs = 15000)]
public sealed record CloseSession(Guid SessionId, long Epoch) : ICommand<SessionAcknowledgement>;

// Successful detach and close replies have no payload on the v1 wire.
public readonly record struct SessionAcknowledgement;
