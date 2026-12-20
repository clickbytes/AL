using AL.Session.Contracts;

namespace AL.Desktop;

internal readonly record struct ResourceTarget(Guid Generation, Guid? View, Guid Session, long Epoch, bool Exited,
    SessionTarget? Writer, long Revision);

internal sealed record ResourceViewState(ResourceTarget Target, SessionInfo? Session, string Shell,
    TerminalResourceSnapshot? Resources, TerminalDomainsSnapshot? Domains, string? Message, bool Busy)
{
    internal PresentationPhase? Failure { get; init; }
    internal PresentationPhase Phase => Busy ? PresentationPhase.Loading : Failure ??
        (Resources is null ? PresentationPhase.Empty : PresentationPhase.Ready);

    internal bool CanApply => Phase == PresentationPhase.Ready && !Target.Exited &&
        SessionCpuLimit.IsWriter(Session, Target.Session, Target.Epoch) && SessionCpuLimit.CanApply(Session, Target.Writer) &&
        Resources?.LocalCpuBasisPoints is { State: ResourceReadingState.Known, Value: int cap } && SessionCpuLimit.Valid(cap);
}
