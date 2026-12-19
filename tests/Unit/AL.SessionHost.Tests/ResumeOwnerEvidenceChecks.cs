using AL.Discovery;
using AL.SessionHost;

namespace AL.SessionHost.Tests;

internal static class ResumeOwnerEvidenceChecks
{
    internal static void Run()
    {
        var owner = Guid.NewGuid();
        var context = new ResumeContext(new ResumeAdapterIdentity("fixture", "1", "installation"), "profile", "project", "account", "domain");
        var ledger = new ResumeOwnerEvidenceLedger(owner, 2);
        var query = NewQuery(context);
        Check(ledger.Read(context, query) is null &&
            !ledger.TryRecordAuthoritativeOutcome(context, query, new ResumeAdapterResult(ResumeStartOutcome.NotStarted)),
            "an outcome cannot be recorded before the activation boundary");

        var accepted = 0;
        Parallel.For(0, 32, _ =>
        {
            var result = ledger.Begin(context, query);
            if (result == ResumeEvidenceAdmission.Recorded) Interlocked.Increment(ref accepted);
            else Check(result == ResumeEvidenceAdmission.AlreadyRecorded, "duplicate admission outcome");
        });
        Check(accepted == 1, "one activation boundary for 32 readers of the same request");
        var initial = ledger.Read(context, query);
        Check(initial == new ResumeOwnerEvidence(query, new ResumeAuthenticatedOwner(context.Adapter, owner), ResumeStartOutcome.Unknown),
            "receipt begins Unknown and tied to current owner");

        var alternateReference = query with { Request = query.Request with { Reference = "different reference" } };
        var alternateToken = query with { ReservationId = Guid.NewGuid() };
        var alternateContext = context with { AccountId = "other account" };
        var alternateProject = context with { ProjectId = "other project" };
        var alteredInstallation = context with { Adapter = context.Adapter with { InstallationId = "other installation" } };
        Check(ledger.Begin(context, alternateReference) == ResumeEvidenceAdmission.Conflict &&
            ledger.Begin(context, alternateToken) == ResumeEvidenceAdmission.Conflict &&
            ledger.Begin(context, NewQuery(context) with { ReservationId = query.ReservationId }) == ResumeEvidenceAdmission.Conflict,
            "request key and reservation cannot be reused for another exact operation");
        Check(ledger.Begin(alternateContext, query) == ResumeEvidenceAdmission.Invalid &&
            ledger.Read(alternateContext, query) is null && ledger.Read(alternateProject, query) is null &&
            ledger.Read(alteredInstallation, query) is null && ledger.Read(context, alternateReference) is null &&
            ledger.Read(context, alternateToken) is null, "evidence is scoped to the exact authenticated identity and request");
        Check(ledger.Begin(context, query with { Request = query.Request with { Reference = new string('x', 1025) } }) ==
            ResumeEvidenceAdmission.Invalid, "reference size is bounded");

        Check(!ledger.TryRecordAuthoritativeOutcome(context, query, new ResumeAdapterResult(ResumeStartOutcome.Unknown)) &&
            !ledger.TryRecordAuthoritativeOutcome(context, query, new ResumeAdapterResult(ResumeStartOutcome.Started, query.Request.Key.SourceGeneration)) &&
            !ledger.TryRecordAuthoritativeOutcome(alternateContext, query, new ResumeAdapterResult(ResumeStartOutcome.NotStarted)) &&
            !ledger.TryRecordAuthoritativeOutcome(context, alternateToken, new ResumeAdapterResult(ResumeStartOutcome.NotStarted)) &&
            ledger.Read(context, query) == initial, "malformed or inexact outcomes preserve Unknown");

        var fresh = Guid.NewGuid();
        ResumeAdapterResult[] outcomes = [new(ResumeStartOutcome.Started, fresh), new(ResumeStartOutcome.NotStarted)];
        var resolved = 0;
        Parallel.ForEach(outcomes, outcome =>
        {
            if (ledger.TryRecordAuthoritativeOutcome(context, query, outcome)) Interlocked.Increment(ref resolved);
        });
        Check(resolved == 1 && ledger.Read(context, query) is { Outcome: not ResumeStartOutcome.Unknown }, "one authoritative completion wins");
        var completed = ledger.Read(context, query)!;
        Check(ledger.TryRecordAuthoritativeOutcome(context, query, new ResumeAdapterResult(completed.Outcome, completed.ResultGeneration)) &&
            ledger.Read(context, query) == completed, "same authoritative outcome is idempotent");
        var blockedAttempt = new ResumeAttempt(query.ReservationId, new ResumeAttemptScope(context, query.Request.Kind), ResumeAttemptState.Unknown);
        Check(ResumeReconciliation.Evaluate(query.Request.Key, blockedAttempt, query, context,
            new ResumeAuthenticatedOwner(context.Adapter, owner), completed).Transition is not null,
            "owner receipt can feed the existing reconciliation contract");

        var second = NewQuery(context);
        Check(ledger.Begin(context, second) == ResumeEvidenceAdmission.Recorded &&
            ledger.Begin(context, NewQuery(context)) == ResumeEvidenceAdmission.CapacityReached &&
            ledger.Read(context, query) == completed && ledger.Read(context, second)?.Outcome == ResumeStartOutcome.Unknown,
            "full ledger preserves completed and ambiguous receipts");
        Check(new ResumeOwnerEvidenceLedger(Guid.NewGuid()).Read(context, query) is null, "replacement owner does not inherit receipts");
        Console.WriteLine("PASS bounded resume owner evidence, exact scope, concurrent activation and authoritative completion");
    }

    private static ResumeReconciliationQuery NewQuery(ResumeContext context) => new(
        new ResumeRequest(new ResumeAttemptKey(Guid.NewGuid(), Guid.NewGuid()), context, ResumeKind.Conversation, "opaque reference"),
        Guid.NewGuid());

    private static void Check(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
    }
}
