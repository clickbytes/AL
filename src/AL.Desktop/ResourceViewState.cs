using AL.Session.Contracts;

namespace AL.Desktop;

internal readonly record struct ResourceTarget(Guid Generation, Guid? View, Guid Session, long Epoch, bool Exited,
    SessionTarget? Writer, long Revision);

internal sealed record ResourceViewState(ResourceTarget Target, SessionInfo? Session, string Shell,
    TerminalResourceSnapshot? Resources, TerminalDomainsSnapshot? Domains, string? Message, bool Busy)
{
    internal bool CanApply => !Busy && Target.Writer is not null && Session is { Exited: false } &&
        Resources?.LocalCpuBasisPoints.State == ResourceReadingState.Known;
}
