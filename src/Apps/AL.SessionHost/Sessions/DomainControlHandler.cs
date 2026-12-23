using AL.Runtime.Resources;
using AL.Session.Contracts;
using global::Modules;

namespace AL.SessionHost;

internal sealed partial class SessionDirectory
{
    private TerminalDomainsSnapshot DescribeDomains()
    {
        var snapshot = admission.Snapshot();
        return new(SessionDomainPolicy.Slots(snapshot.RootCeiling), snapshot.Sessions.Count,
            snapshot.Domains.Select(domain => new TerminalDomainSnapshot(domain.DomainId,
                SessionDomainPolicy.Slots(domain.Ceiling),
                snapshot.Sessions.Count(session => session.DomainId == domain.DomainId),
                SessionDomainPolicy.Slots(domain.EffectiveCeiling))).ToArray());
    }

    internal sealed class DomainQuery(SessionDirectory directory) : IHandler<ListAdmissionDomains, TerminalDomainsSnapshot>
    {
        public Task<TerminalDomainsSnapshot> HandleAsync(ListAdmissionDomains request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(directory.DescribeDomains());
        }
    }

    internal sealed class DomainControlHandler(SessionDirectory directory, OwnedSession.ControlHandler writer,
        string domain) : IHandler<SetDomainSlotLimit, TerminalDomainsSnapshot>
    {
        public Task<TerminalDomainsSnapshot> HandleAsync(SetDomainSlotLimit request, CancellationToken ct) =>
            writer.AsWriterAsync(request.SessionId, request.Epoch, ct, () =>
            {
                if (domain != request.Domain) throw new ModuleError(SessionErrorCodes.DomainMismatch);
                if (!SessionDomainPolicy.IsSlotLimit(domain, request.Slots.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                    throw new ModuleError(SessionErrorCodes.InvalidDomainLimit);
                var ceiling = SessionDomainPolicy.ForSlots(request.Slots);
                if (directory.admission.TryUpdateDomain(domain, ceiling) != AdmissionResult.Accepted)
                    throw new ModuleError(SessionErrorCodes.DomainLimitInUse);
                return directory.DescribeDomains();
            });
    }
}
