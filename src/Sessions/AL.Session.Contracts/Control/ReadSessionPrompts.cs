using global::Modules;

namespace AL.Session.Contracts;

[Operation("al.session.terminal.prompts", 1, "Read the prompt rows and the folder that the attached terminal reports.", TimeoutMs = 15000)]
public sealed record ReadSessionPrompts(Guid SessionId) : IQuery<TerminalPrompts>;
