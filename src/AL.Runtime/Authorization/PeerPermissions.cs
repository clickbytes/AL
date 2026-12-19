namespace AL.Runtime.Authorization;

internal readonly record struct AuthenticatedPeer(int ProcessId, long StartTimeUtcTicks);

[Flags]
internal enum BrokerPermission
{
    None = 0,
    Status = 1,
    Measure = 2,
}

internal readonly record struct AuthorizationLease(
    BrokerAuthorization Issuer, AuthenticatedPeer Peer, BrokerPermission Operation, long Version, long PolicyVersion);
