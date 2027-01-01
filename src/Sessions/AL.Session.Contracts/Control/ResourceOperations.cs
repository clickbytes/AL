using global::Modules;

namespace AL.Session.Contracts;

[Operation("al.session.resources", 1, "Read the attached terminal's resource limits and usage.", TimeoutMs = 15000)]
public sealed record ReadSessionResources(Guid SessionId) : IQuery<TerminalResourceSnapshot>;

[Operation("al.session.resources.limits", 1, "Set the terminal limits with the current writer lease.", TimeoutMs = 15000)]
public sealed record SetSessionLimits(Guid SessionId, long Epoch, TerminalJobLimits Limits) : ICommand<TerminalResourceSnapshot>;

[Operation("al.session.domains", 1, "Read host admission domains and reserved slots.", TimeoutMs = 15000)]
public sealed record ListAdmissionDomains : IQuery<TerminalDomainsSnapshot>;

[Operation("al.session.domains.limit", 1, "Adjust the terminal domain's slot limit.", TimeoutMs = 15000)]
public sealed record SetDomainSlotLimit(Guid SessionId, long Epoch, string Domain, int Slots) : ICommand<TerminalDomainsSnapshot>;
