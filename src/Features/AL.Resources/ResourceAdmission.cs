namespace AL.Resources;

/// <summary>The place of one terminal. It is returned once.</summary>
public readonly record struct ReservationToken(Guid Id);

/// <summary>The places of one domain. The effective limit is never above the limit of all domains together.</summary>
public sealed record DomainSlots(string DomainId, int Limit, int Taken, int EffectiveLimit);

public sealed record AdmissionSnapshot(int Limit, int Taken, IReadOnlyList<DomainSlots> Domains);

/// <summary>Atomic counting of the terminals in a fixed set of domains and in all of them together.</summary>
public sealed class ResourceAdmission
{
    private sealed class Domain(int limit)
    {
        internal int Limit = limit;
        internal int Taken;
    }

    private readonly object gate = new();
    private readonly Dictionary<string, Domain> domains = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, Domain> places = new();
    private readonly int total;

    public ResourceAdmission(int total, IReadOnlyDictionary<string, int> domainLimits)
    {
        ArgumentNullException.ThrowIfNull(domainLimits);
        ArgumentOutOfRangeException.ThrowIfLessThan(total, 1);
        if (domainLimits.Count == 0) throw new ArgumentException("At least one domain is required.", nameof(domainLimits));
        foreach (var (id, limit) in domainLimits)
        {
            if (string.IsNullOrWhiteSpace(id) || limit < 1)
                throw new ArgumentException("Every domain needs a name and a positive limit.", nameof(domainLimits));
            domains.Add(id, new Domain(limit));
        }
        this.total = total;
    }

    /// <summary>False when the domain or the host is full, and for a domain that does not exist.</summary>
    public bool TryReserve(string domainId, out ReservationToken token)
    {
        token = default;
        lock (gate)
        {
            if (!domains.TryGetValue(domainId, out var domain) || domain.Taken >= domain.Limit || places.Count >= total)
                return false;
            token = new ReservationToken(Guid.NewGuid());
            places.Add(token.Id, domain);
            domain.Taken++;
            return true;
        }
    }

    /// <summary>A domain cannot get a limit below the number of terminals that it has.</summary>
    public bool TrySetLimit(string domainId, int limit)
    {
        lock (gate)
        {
            if (!domains.TryGetValue(domainId, out var domain) || limit < 1 || limit < domain.Taken) return false;
            domain.Limit = limit;
            return true;
        }
    }

    public bool Release(ReservationToken token)
    {
        lock (gate)
        {
            if (!places.Remove(token.Id, out var domain)) return false;
            domain.Taken--;
            return true;
        }
    }

    public AdmissionSnapshot Snapshot()
    {
        lock (gate)
        {
            var slots = domains.Select(entry => new DomainSlots(entry.Key, entry.Value.Limit, entry.Value.Taken,
                Math.Min(total, entry.Value.Limit))).ToArray();
            return new AdmissionSnapshot(total, places.Count, Array.AsReadOnly(slots));
        }
    }
}
