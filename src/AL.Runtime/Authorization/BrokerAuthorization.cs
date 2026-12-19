using Modules;

namespace AL.Runtime.Authorization;

internal sealed class BrokerAuthorization
{
    private const BrokerPermission AllPermissions = BrokerPermission.Status | BrokerPermission.Measure;
    private readonly record struct GrantState(BrokerPermission Permissions, long Version);

    private readonly object gate = new();
    private readonly Dictionary<AuthenticatedPeer, GrantState> grants = new();
    private readonly Guid generation;
    private readonly int capacity;
    private long version;
    private BrokerPermission ceiling = AllPermissions;
    private long policyVersion;

    // Owner restrictions intersect individual grants. Reopening the ceiling
    // must not revive work queued before a restriction or expand a peer grant.
    internal void Restrict(BrokerPermission allowed)
    {
        if ((allowed & ~AllPermissions) != 0) throw new ArgumentOutOfRangeException(nameof(allowed));
        lock (gate)
        {
            if (ceiling == allowed) return;
            policyVersion = checked(policyVersion + 1);
            ceiling = allowed;
        }
    }

    internal BrokerAuthorization(Guid generation, int capacity = 4096)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        this.generation = generation;
        this.capacity = capacity;
    }

    // Called only by the broker after it verifies eligibility for defaults.
    internal void Bootstrap(AuthenticatedPeer peer, BrokerPermission permissions)
    {
        lock (gate)
        {
            if (!grants.ContainsKey(peer))
                SetGrant(peer, permissions);
        }
    }

    internal void Grant(AuthenticatedPeer peer, BrokerPermission permissions)
    {
        lock (gate)
            SetGrant(peer, permissions);
    }

    internal void Revoke(AuthenticatedPeer peer) => Grant(peer, BrokerPermission.None);

    // The caller must establish that this specific process lifetime has ended.
    internal void ForgetExited(AuthenticatedPeer peer)
    {
        lock (gate)
            grants.Remove(peer);
    }

    internal AuthorizationLease Capture(
        AuthenticatedPeer peer, BrokerPermission operation, Guid? expectedGeneration)
    {
        if (expectedGeneration is Guid expected && expected != generation)
            throw new ModuleError("stale_generation");

        lock (gate)
        {
            GrantState grant = CheckPermission(peer, operation);
            return new(this, peer, operation, grant.Version, policyVersion);
        }
    }

    // Start the handler under the same lock as grant changes. An async handler
    // owns its work once started and can finish without holding this lock.
    internal TResult Execute<TResult>(AuthorizationLease lease, Func<TResult> start)
    {
        lock (gate)
        {
            if (!ReferenceEquals(lease.Issuer, this))
                throw new ModuleError("stale_generation");

            GrantState grant = CheckPermission(lease.Peer, lease.Operation);
            if (grant.Version != lease.Version || policyVersion != lease.PolicyVersion)
                throw new ModuleError("access_denied");

            return start();
        }
    }

    private void SetGrant(AuthenticatedPeer peer, BrokerPermission permissions)
    {
        if (peer.ProcessId <= 0 || peer.StartTimeUtcTicks <= 0 ||
            (permissions & ~AllPermissions) != 0 ||
            (grants.Count == capacity && !grants.ContainsKey(peer)))
            throw new ModuleError("access_denied");

        grants[peer] = new(permissions, checked(++version));
    }

    private GrantState CheckPermission(AuthenticatedPeer peer, BrokerPermission operation)
    {
        if (operation is not (BrokerPermission.Status or BrokerPermission.Measure) ||
            !grants.TryGetValue(peer, out GrantState grant) ||
            (grant.Permissions & ceiling & operation) == 0)
            throw new ModuleError("access_denied");

        return grant;
    }
}
