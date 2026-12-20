namespace AL.Runtime.Resources;

/// <summary>Requested admission capacity in host CPU basis points, bytes, and process slots.</summary>
/// <remarks>Reservations are accounting values. They imply neither OS enforcement nor throughput.</remarks>
public readonly record struct ResourceBudget(int HostCpuBasisPoints, long MemoryBytes, int ProcessSlots)
{
    internal bool IsPositive => HostCpuBasisPoints is > 0 and <= 10_000 && MemoryBytes > 0 && ProcessSlots > 0;

    internal bool Fits(ResourceBudget ceiling) => HostCpuBasisPoints <= ceiling.HostCpuBasisPoints &&
        MemoryBytes <= ceiling.MemoryBytes && ProcessSlots <= ceiling.ProcessSlots;

    internal static ResourceBudget Min(ResourceBudget a, ResourceBudget b) =>
        new(Math.Min(a.HostCpuBasisPoints, b.HostCpuBasisPoints), Math.Min(a.MemoryBytes, b.MemoryBytes),
            Math.Min(a.ProcessSlots, b.ProcessSlots));

    internal ResourceBudget Add(ResourceBudget amount) =>
        new(checked(HostCpuBasisPoints + amount.HostCpuBasisPoints), checked(MemoryBytes + amount.MemoryBytes),
            checked(ProcessSlots + amount.ProcessSlots));

    internal ResourceBudget Subtract(ResourceBudget amount) =>
        new(HostCpuBasisPoints - amount.HostCpuBasisPoints, MemoryBytes - amount.MemoryBytes,
            ProcessSlots - amount.ProcessSlots);
}

public enum AdmissionResult { Accepted, InvalidBudget, InvalidIdentity, UnknownDomain, DuplicateSession,
    UnknownReservation, SessionCeiling, DomainCeiling, RootCeiling, ApplyRejected }

public readonly record struct ReservationToken(Guid SessionId, Guid LeaseId);

public sealed record DomainBudgetSnapshot(string DomainId, ResourceBudget Ceiling, ResourceBudget EffectiveCeiling,
    ResourceBudget Reserved);

public sealed record ReservationSnapshot(ReservationToken Token, string DomainId, ResourceBudget Requested,
    ResourceBudget SessionCeiling);

public sealed record AdmissionSnapshot(ResourceBudget RootCeiling, ResourceBudget Reserved,
    IReadOnlyList<DomainBudgetSnapshot> Domains, IReadOnlyList<ReservationSnapshot> Sessions);

/// <summary>Atomic accounting for a fixed set of domains and their active reservations.</summary>
public sealed class ResourceAdmission
{
    private sealed class Domain(ResourceBudget ceiling)
    {
        internal ResourceBudget Ceiling = ceiling;
        internal ResourceBudget Reserved;
    }

    private readonly object gate = new();
    private readonly Dictionary<string, Domain> domains = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, ReservationSnapshot> sessions = new();
    private ResourceBudget rootCeiling;
    private ResourceBudget reserved;

    public ResourceAdmission(ResourceBudget rootCeiling, IReadOnlyDictionary<string, ResourceBudget> domainCeilings)
    {
        ArgumentNullException.ThrowIfNull(domainCeilings);
        if (!rootCeiling.IsPositive) throw new ArgumentOutOfRangeException(nameof(rootCeiling));
        if (domainCeilings.Count == 0) throw new ArgumentException("At least one domain is required.", nameof(domainCeilings));
        foreach (var (id, ceiling) in domainCeilings)
        {
            if (string.IsNullOrWhiteSpace(id) || !ceiling.IsPositive)
                throw new ArgumentException("Every domain needs a name and a positive ceiling.", nameof(domainCeilings));
            domains.Add(id, new Domain(ceiling));
        }
        this.rootCeiling = rootCeiling;
    }

    public AdmissionResult TryReserve(Guid sessionId, string domainId, ResourceBudget requested,
        ResourceBudget sessionCeiling, out ReservationToken token)
    {
        token = default;
        if (sessionId == Guid.Empty || string.IsNullOrWhiteSpace(domainId)) return AdmissionResult.InvalidIdentity;
        if (!requested.IsPositive || !sessionCeiling.IsPositive) return AdmissionResult.InvalidBudget;
        lock (gate)
        {
            if (!domains.TryGetValue(domainId, out var domain)) return AdmissionResult.UnknownDomain;
            if (sessions.ContainsKey(sessionId)) return AdmissionResult.DuplicateSession;
            var result = CheckCapacity(domain, sessionCeiling, requested, default);
            if (result != AdmissionResult.Accepted) return result;

            token = new ReservationToken(sessionId, Guid.NewGuid());
            sessions.Add(sessionId, new ReservationSnapshot(token, domainId, requested, sessionCeiling));
            domain.Reserved = domain.Reserved.Add(requested);
            reserved = reserved.Add(requested);
            return AdmissionResult.Accepted;
        }
    }

    public AdmissionResult TryUpdateReservation(ReservationToken token, ResourceBudget requested)
        => TryUpdateReservation(token, requested, static () => true);

    // The short synchronous callback runs under the admission lock. A refused OS
    // application leaves capacity unchanged and cannot race another reservation.
    public AdmissionResult TryUpdateReservation(ReservationToken token, ResourceBudget requested, Func<bool> apply)
    {
        if (!requested.IsPositive) return AdmissionResult.InvalidBudget;
        lock (gate)
        {
            if (!sessions.TryGetValue(token.SessionId, out var session) || session.Token != token)
                return AdmissionResult.UnknownReservation;
            var domain = domains[session.DomainId];
            var result = CheckCapacity(domain, session.SessionCeiling, requested, session.Requested);
            if (result != AdmissionResult.Accepted) return result;

            if (!apply()) return AdmissionResult.ApplyRejected;
            sessions[token.SessionId] = session with { Requested = requested };
            domain.Reserved = domain.Reserved.Subtract(session.Requested).Add(requested);
            reserved = reserved.Subtract(session.Requested).Add(requested);
            return AdmissionResult.Accepted;
        }
    }

    public AdmissionResult TryUpdateRoot(ResourceBudget ceiling)
    {
        if (!ceiling.IsPositive) return AdmissionResult.InvalidBudget;
        lock (gate)
        {
            if (!reserved.Fits(ceiling)) return AdmissionResult.RootCeiling;
            rootCeiling = ceiling;
            return AdmissionResult.Accepted;
        }
    }

    public AdmissionResult TryUpdateDomain(string domainId, ResourceBudget ceiling)
    {
        if (string.IsNullOrWhiteSpace(domainId)) return AdmissionResult.InvalidIdentity;
        if (!ceiling.IsPositive) return AdmissionResult.InvalidBudget;
        lock (gate)
        {
            if (!domains.TryGetValue(domainId, out var domain)) return AdmissionResult.UnknownDomain;
            if (!domain.Reserved.Fits(ceiling)) return AdmissionResult.DomainCeiling;
            domain.Ceiling = ceiling;
            return AdmissionResult.Accepted;
        }
    }

    public bool Release(ReservationToken token)
    {
        lock (gate)
        {
            if (!sessions.TryGetValue(token.SessionId, out var session) || session.Token != token) return false;
            sessions.Remove(token.SessionId);
            var domain = domains[session.DomainId];
            domain.Reserved = domain.Reserved.Subtract(session.Requested);
            reserved = reserved.Subtract(session.Requested);
            return true;
        }
    }

    public AdmissionSnapshot Snapshot()
    {
        lock (gate)
        {
            var domainSnapshots = domains.Select(entry => new DomainBudgetSnapshot(entry.Key, entry.Value.Ceiling,
                ResourceBudget.Min(rootCeiling, entry.Value.Ceiling), entry.Value.Reserved)).ToArray();
            return new AdmissionSnapshot(rootCeiling, reserved, Array.AsReadOnly(domainSnapshots),
                Array.AsReadOnly(sessions.Values.ToArray()));
        }
    }

    private AdmissionResult CheckCapacity(Domain domain, ResourceBudget sessionCeiling, ResourceBudget requested,
        ResourceBudget previous)
    {
        if (!requested.Fits(sessionCeiling)) return AdmissionResult.SessionCeiling;
        // Compare with remaining capacity before adding, including when ceilings approach numeric limits.
        if (!requested.Fits(domain.Ceiling.Subtract(domain.Reserved.Subtract(previous))))
            return AdmissionResult.DomainCeiling;
        if (!requested.Fits(rootCeiling.Subtract(reserved.Subtract(previous)))) return AdmissionResult.RootCeiling;
        return AdmissionResult.Accepted;
    }
}
