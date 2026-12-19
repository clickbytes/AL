using AL.Runtime.Authorization;
using AL.Runtime.ConsoleApi;
using Modules;

namespace AL.Runtime.Broker;

internal sealed record AuthorizedMeasurement(ReadMeasurement Query, AuthorizationLease Lease) : IQuery<Measured>;

// Revalidate at dispatch, after the wait in the bounded queue. No lease travels on the wire.
internal sealed class AuthorizedHandler(BrokerAuthorization policy, IHandler<ReadMeasurement,Measured> inner)
    : IHandler<AuthorizedMeasurement,Measured>
{
    public Task<Measured> HandleAsync(AuthorizedMeasurement request, CancellationToken ct)
    {
        if (request.Lease.Operation != BrokerPermission.Measure)
            throw new ModuleError("access_denied");
        return policy.Execute(request.Lease, () => inner.HandleAsync(request.Query, ct));
    }
}
