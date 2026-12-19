namespace AL.Discovery;

public sealed record ResumeReconciliationQuery(ResumeRequest Request, Guid ReservationId);

public sealed record ResumeAuthenticatedOwner(ResumeAdapterIdentity Adapter, Guid OwnerGeneration);

public sealed record ResumeOwnerEvidence(ResumeReconciliationQuery Query, ResumeAuthenticatedOwner Owner,
    ResumeStartOutcome Outcome, Guid? ResultGeneration = null);

/// <summary>A read-only adapter for an authenticated current owner and its launch receipts.</summary>
/// <remarks>
/// The adapter must obtain owner identity from the authenticated channel. A receipt must refer to the exact
/// request and reservation recorded by that owner at the launch boundary. Absence of a receipt is not a
/// negative receipt. A negative receipt certifies that the launch did not occur.
/// </remarks>
public interface IResumeOwnerEvidenceReader
{
    ResumeAuthenticatedOwner? AuthenticatedOwner { get; }
    ValueTask<ResumeOwnerEvidence?> ReadAsync(ResumeReconciliationQuery query, CancellationToken cancellation);
}

public enum ResumeReconciliationStatus { InvalidAttempt, EvidenceUnavailable, EvidenceMismatch, Started, NotStarted }

/// <summary>A proposed update for an exact compare-and-swap by a separate durable store.</summary>
public sealed class ResumeReconciliationTransition
{
    internal ResumeReconciliationTransition(ResumeAttemptKey key, ResumeAttempt expected, ResumeAttempt completed)
    {
        Key = key;
        Expected = expected;
        Completed = completed;
    }

    public ResumeAttemptKey Key { get; }
    public ResumeAttempt Expected { get; }
    public ResumeAttempt Completed { get; }
}

public sealed record ResumeReconciliationResult(ResumeReconciliationStatus Status, ResumeReconciliationTransition? Transition = null);

public static class ResumeReconciliation
{
    /// <summary>Reads evidence and projects a transition. This method has no launch or persistence capability.</summary>
    public static async ValueTask<ResumeReconciliationResult> ReconcileAsync(ResumeAttemptKey storedKey,
        ResumeAttempt attempt, ResumeReconciliationQuery query, ResumeContext current, IResumeOwnerEvidenceReader reader,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(reader);
        cancellation.ThrowIfCancellationRequested();
        if (!MatchesAttempt(storedKey, attempt, query, current)) return new(ResumeReconciliationStatus.InvalidAttempt);
        if (reader.AuthenticatedOwner is not { } owner || owner.OwnerGeneration == Guid.Empty)
            return new(ResumeReconciliationStatus.EvidenceUnavailable);
        if (owner.Adapter != current.Adapter) return new(ResumeReconciliationStatus.EvidenceMismatch);

        ResumeOwnerEvidence? evidence;
        try { evidence = await reader.ReadAsync(query, cancellation).ConfigureAwait(false); }
        catch (IOException) { return new(ResumeReconciliationStatus.EvidenceUnavailable); }
        catch (TimeoutException) { return new(ResumeReconciliationStatus.EvidenceUnavailable); }
        cancellation.ThrowIfCancellationRequested();
        if (reader.AuthenticatedOwner != owner) return new(ResumeReconciliationStatus.EvidenceMismatch);
        return Evaluate(storedKey, attempt, query, current, owner, evidence);
    }

    /// <summary>Validates an authenticated owner's receipt without performing I/O.</summary>
    public static ResumeReconciliationResult Evaluate(ResumeAttemptKey storedKey, ResumeAttempt attempt,
        ResumeReconciliationQuery query, ResumeContext current, ResumeAuthenticatedOwner owner, ResumeOwnerEvidence? evidence)
    {
        if (!MatchesAttempt(storedKey, attempt, query, current)) return new(ResumeReconciliationStatus.InvalidAttempt);
        if (owner.OwnerGeneration == Guid.Empty || owner.Adapter != current.Adapter)
            return new(ResumeReconciliationStatus.EvidenceMismatch);
        if (evidence is null) return new(ResumeReconciliationStatus.EvidenceUnavailable);
        if (evidence.Owner != owner || evidence.Query != query) return new(ResumeReconciliationStatus.EvidenceMismatch);

        return evidence switch
        {
            { Outcome: ResumeStartOutcome.Started, ResultGeneration: { } fresh }
                when fresh != Guid.Empty && fresh != storedKey.SourceGeneration =>
                new(ResumeReconciliationStatus.Started, new ResumeReconciliationTransition(storedKey, attempt,
                    attempt with { State = ResumeAttemptState.Started, Generation = fresh })),
            { Outcome: ResumeStartOutcome.NotStarted, ResultGeneration: null } =>
                new(ResumeReconciliationStatus.NotStarted, new ResumeReconciliationTransition(storedKey, attempt,
                    attempt with { State = ResumeAttemptState.NotStarted })),
            { Outcome: ResumeStartOutcome.Unknown, ResultGeneration: null } => new(ResumeReconciliationStatus.EvidenceUnavailable),
            _ => new(ResumeReconciliationStatus.EvidenceMismatch)
        };
    }

    private static bool MatchesAttempt(ResumeAttemptKey storedKey, ResumeAttempt attempt,
        ResumeReconciliationQuery query, ResumeContext current) =>
        storedKey.SessionId != Guid.Empty && storedKey.SourceGeneration != Guid.Empty &&
        attempt is { State: ResumeAttemptState.Reserved or ResumeAttemptState.Unknown, Generation: null } &&
        attempt.ReservationId != Guid.Empty && query.ReservationId == attempt.ReservationId &&
        query.Request is { } request && request.Key == storedKey && request.Context == current &&
        current.Adapter is not null && request.Kind is ResumeKind.Conversation or ResumeKind.Checkpoint &&
        !string.IsNullOrWhiteSpace(request.Reference) && attempt.Scope == new ResumeAttemptScope(current, request.Kind);
}
