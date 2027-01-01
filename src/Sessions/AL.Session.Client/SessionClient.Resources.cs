using System.Globalization;
using AL.Session.Contracts;
using AL.Session.Transport;
using global::Modules;

namespace AL.Session.Client;

public sealed partial class SessionClient :
    IClient<ReadSessionResources, TerminalResourceSnapshot>,
    IClient<SetSessionLimits, TerminalResourceSnapshot>,
    IClient<ListAdmissionDomains, TerminalDomainsSnapshot>,
    IClient<SetDomainSlotLimit, TerminalDomainsSnapshot>
{
    public async Task<TerminalResourceSnapshot> SendAsync(ReadSessionResources request, CancellationToken ct) =>
        Resources(await control.CallAsync(New("resources", request.SessionId), ct));

    public async Task<TerminalResourceSnapshot> SendAsync(SetSessionLimits request, CancellationToken ct) =>
        Resources(await control.CallAsync(New("resources.limits", request.SessionId, request.Epoch) with
        {
            Limits = request.Limits
        }, ct));

    public async Task<TerminalDomainsSnapshot> SendAsync(ListAdmissionDomains request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Domains(await control.CallAsync(New("domains"), ct));
    }

    public async Task<TerminalDomainsSnapshot> SendAsync(SetDomainSlotLimit request, CancellationToken ct) =>
        Domains(await control.CallAsync(New("domains.limit", request.SessionId, request.Epoch) with
        {
            Domain = request.Domain, Text = request.Slots.ToString(CultureInfo.InvariantCulture)
        }, ct));

    private static TerminalResourceSnapshot Resources(Reply reply)
    {
        var resources = reply.Resources ?? throw new InvalidDataException("missing_resources");
        // A budget trusts these two: an origin that cannot be true would let it remove a limit that it must keep.
        return resources.HasValidOrigin() ? resources : throw new InvalidDataException("invalid_resources");
    }

    private static TerminalDomainsSnapshot Domains(Reply reply) =>
        reply is { Domains: { } entries, RootSlotLimit: int limit, RootReservedSlots: int reserved }
            ? new(limit, reserved, entries) : throw new InvalidDataException("missing_domains");
}
