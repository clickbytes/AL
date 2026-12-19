using AL.Discovery;

namespace AL.SessionHost;

internal enum ResumeEvidenceAdmission { Recorded, AlreadyRecorded, Conflict, CapacityReached, Invalid }

/// <summary>Owner-lifetime receipts for an exact resume attempt, recorded before crossing the launch boundary.</summary>
/// <remarks>
/// The caller must supply a server-derived resume context from an authenticated adapter. A matching request body
/// does not authenticate that context. Only an authoritative launch outcome may replace the initial Unknown receipt.
/// A full ledger denies new attempts and preserves existing receipts. Owner replacement loses the ledger, so an
/// absent receipt after replacement cannot establish that an earlier owner did not launch.
/// </remarks>
internal sealed class ResumeOwnerEvidenceLedger
{
    private const int DefaultCapacity = 128;
    private const int MaximumCapacity = 1024;
    private const int MaximumIdentityLength = 256;
    private const int MaximumReferenceLength = 1024;
    private readonly object gate = new();
    private readonly Dictionary<ResumeAttemptKey, ResumeOwnerEvidence> receipts = new();
    private readonly HashSet<Guid> reservations = new();
    private readonly Guid ownerGeneration;
    private readonly int capacity;

    internal ResumeOwnerEvidenceLedger(Guid ownerGeneration, int capacity = DefaultCapacity)
    {
        if (ownerGeneration == Guid.Empty) throw new ArgumentException("An owner generation is required.", nameof(ownerGeneration));
        if (capacity is < 1 or > MaximumCapacity) throw new ArgumentOutOfRangeException(nameof(capacity));
        this.ownerGeneration = ownerGeneration;
        this.capacity = capacity;
    }

    // Only Recorded allows the caller to cross the effect boundary.
    internal ResumeEvidenceAdmission Begin(ResumeContext authenticatedContext, ResumeReconciliationQuery query)
    {
        if (!Valid(authenticatedContext, query)) return ResumeEvidenceAdmission.Invalid;
        lock (gate)
        {
            var key = query.Request.Key;
            if (receipts.TryGetValue(key, out var existing))
                return existing.Query == query ? ResumeEvidenceAdmission.AlreadyRecorded : ResumeEvidenceAdmission.Conflict;
            if (reservations.Contains(query.ReservationId)) return ResumeEvidenceAdmission.Conflict;
            if (receipts.Count == capacity) return ResumeEvidenceAdmission.CapacityReached;

            receipts.Add(key, new ResumeOwnerEvidence(query, new ResumeAuthenticatedOwner(authenticatedContext.Adapter, ownerGeneration),
                ResumeStartOutcome.Unknown));
            reservations.Add(query.ReservationId);
            return ResumeEvidenceAdmission.Recorded;
        }
    }

    internal ResumeOwnerEvidence? Read(ResumeContext authenticatedContext, ResumeReconciliationQuery query)
    {
        if (!Valid(authenticatedContext, query)) return null;
        lock (gate)
        {
            return receipts.TryGetValue(query.Request.Key, out var evidence) && evidence.Query == query ? evidence : null;
        }
    }

    internal bool TryRecordAuthoritativeOutcome(ResumeContext authenticatedContext, ResumeReconciliationQuery query,
        ResumeAdapterResult result)
    {
        if (!Valid(authenticatedContext, query) || !IsAuthoritativeOutcome(query.Request.Key, result)) return false;
        lock (gate)
        {
            var key = query.Request.Key;
            if (!receipts.TryGetValue(key, out var evidence) || evidence.Query != query) return false;
            if (evidence.Outcome != ResumeStartOutcome.Unknown)
                return evidence.Outcome == result.Outcome && evidence.ResultGeneration == result.Generation;

            receipts[key] = evidence with { Outcome = result.Outcome, ResultGeneration = result.Generation };
            return true;
        }
    }

    private static bool IsAuthoritativeOutcome(ResumeAttemptKey key, ResumeAdapterResult result) => result switch
    {
        { Outcome: ResumeStartOutcome.Started, Generation: { } fresh } => fresh != Guid.Empty && fresh != key.SourceGeneration,
        { Outcome: ResumeStartOutcome.NotStarted, Generation: null } => true,
        _ => false
    };

    private static bool Valid(ResumeContext? context, ResumeReconciliationQuery? query) =>
        context?.Adapter is { } adapter && ValidText(adapter.Id) && ValidText(adapter.IntegrationVersion) &&
        ValidText(adapter.InstallationId) && ValidText(context.ProfileId) && ValidText(context.ProjectId) &&
        ValidText(context.AccountId) && ValidText(context.ResourceDomainId) &&
        query is { Request: { } request } && query.ReservationId != Guid.Empty && request.Context == context &&
        request.Key.SessionId != Guid.Empty && request.Key.SourceGeneration != Guid.Empty &&
        request.Kind is ResumeKind.Conversation or ResumeKind.Checkpoint && ValidText(request.Reference, MaximumReferenceLength);

    private static bool ValidText(string? value, int maximum = MaximumIdentityLength) =>
        value is { Length: > 0 } && value.Length <= maximum && !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl);
}
