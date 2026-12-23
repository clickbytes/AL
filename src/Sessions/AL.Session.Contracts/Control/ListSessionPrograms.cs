using global::Modules;

namespace AL.Session.Contracts;

[Operation("al.session.terminal.programs", 1, "List the state that the programs of each live terminal report.", TimeoutMs = 15000)]
public sealed record ListSessionPrograms : IQuery<SessionProgram[]>;
