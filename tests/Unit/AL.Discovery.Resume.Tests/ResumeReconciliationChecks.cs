using AL.Discovery;

internal static class ResumeReconciliationChecks
{
    internal static async Task RunAsync()
    {
        var context = new ResumeContext(new ResumeAdapterIdentity("fixture", "1", "installation"), "profile", "project", "account", "domain");
        var key = new ResumeAttemptKey(Guid.NewGuid(), Guid.NewGuid());
        var request = new ResumeRequest(key, context, ResumeKind.Conversation, "opaque reference");
        var attempt = new ResumeAttempt(Guid.NewGuid(), new ResumeAttemptScope(context, request.Kind), ResumeAttemptState.Reserved);
        var query = new ResumeReconciliationQuery(request, attempt.ReservationId);
        var owner = new ResumeAuthenticatedOwner(context.Adapter, Guid.NewGuid());
        var fresh = Guid.NewGuid();
        var receipt = new ResumeOwnerEvidence(query, owner, ResumeStartOutcome.Started, fresh);
        var reader = new EvidenceReader(owner, receipt);

        var pending = await ResumeReconciliation.ReconcileAsync(key, attempt, query, context, reader);
        Check(pending.Status == ResumeReconciliationStatus.Started && pending.Transition is { } transition &&
            transition.Key == key && transition.Expected == attempt &&
            transition.Completed == attempt with { State = ResumeAttemptState.Started, Generation = fresh }, "exact pending receipt");

        var ambiguous = attempt with { State = ResumeAttemptState.Unknown };
        var known = await ResumeReconciliation.ReconcileAsync(key, ambiguous, query, context, reader);
        Check(known is { Status: ResumeReconciliationStatus.Started, Transition.Expected.State: ResumeAttemptState.Unknown },
            "exact positive receipt resolves an unknown outcome");
        var negative = ResumeReconciliation.Evaluate(key, ambiguous, query, context, owner,
            receipt with { Outcome = ResumeStartOutcome.NotStarted, ResultGeneration = null });
        Check(negative is { Status: ResumeReconciliationStatus.NotStarted, Transition.Completed.Generation: null },
            "explicit authority may attest that a launch never occurred");
        Check(ResumeReconciliation.Evaluate(key, ambiguous, query, context, owner, null) is
            { Status: ResumeReconciliationStatus.EvidenceUnavailable, Transition: null }, "missing receipt proves nothing");

        var queried = reader.Calls;
        Check((await ResumeReconciliation.ReconcileAsync(key, attempt, query with { ReservationId = Guid.NewGuid() }, context, reader)) is
            { Status: ResumeReconciliationStatus.InvalidAttempt, Transition: null } && reader.Calls == queried,
            "wrong reservation is refused before contacting the owner");
        Check(ResumeReconciliation.Evaluate(key with { SessionId = Guid.NewGuid() }, attempt, query, context, owner, receipt) is
            { Status: ResumeReconciliationStatus.InvalidAttempt, Transition: null }, "stored key is bound independently");
        Check(ResumeReconciliation.Evaluate(key, attempt, query, context with { ProjectId = "other" }, owner, receipt) is
            { Status: ResumeReconciliationStatus.InvalidAttempt, Transition: null }, "current scope must match the attempt");
        Check(ResumeReconciliation.Evaluate(key, attempt with { State = ResumeAttemptState.NotStarted }, query, context, owner, receipt) is
            { Status: ResumeReconciliationStatus.InvalidAttempt, Transition: null }, "terminal outcome cannot be changed");

        foreach (var untrusted in new[]
        {
            receipt with { Query = query with { Request = request with { Reference = "different reference" } } },
            receipt with { Query = query with { ReservationId = Guid.NewGuid() } },
            receipt with { Owner = owner with { OwnerGeneration = Guid.NewGuid() } },
            receipt with { ResultGeneration = key.SourceGeneration },
            receipt with { ResultGeneration = Guid.Empty },
            receipt with { Outcome = ResumeStartOutcome.NotStarted }
        })
            Check(ResumeReconciliation.Evaluate(key, ambiguous, query, context, owner, untrusted) is
                { Status: ResumeReconciliationStatus.EvidenceMismatch, Transition: null }, "mismatching receipt cannot mutate state");

        var changedOwner = new EvidenceReader(owner, receipt) { ReplaceOwnerDuringRead = true };
        Check((await ResumeReconciliation.ReconcileAsync(key, attempt, query, context, changedOwner)) is
            { Status: ResumeReconciliationStatus.EvidenceMismatch, Transition: null }, "replacement peer cannot confirm old receipt");
        Console.WriteLine("PASS read-only resume reconciliation requires exact request, reservation and authenticated owner receipt");
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException(label);
    }

    private sealed class EvidenceReader(ResumeAuthenticatedOwner owner, ResumeOwnerEvidence receipt) : IResumeOwnerEvidenceReader
    {
        public ResumeAuthenticatedOwner? AuthenticatedOwner { get; private set; } = owner;
        public bool ReplaceOwnerDuringRead { get; init; }
        public int Calls { get; private set; }

        public ValueTask<ResumeOwnerEvidence?> ReadAsync(ResumeReconciliationQuery query, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            Calls++;
            if (ReplaceOwnerDuringRead) AuthenticatedOwner = AuthenticatedOwner! with { OwnerGeneration = Guid.NewGuid() };
            return ValueTask.FromResult<ResumeOwnerEvidence?>(receipt);
        }
    }
}
