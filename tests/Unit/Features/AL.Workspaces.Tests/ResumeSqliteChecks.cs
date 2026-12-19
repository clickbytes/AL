using System.Text;
using AL.Discovery;
using AL.Workspaces;
using Microsoft.Data.Sqlite;

internal static class ResumeSqliteChecks
{
    internal static async Task RunAsync()
    {
        var directory = Directory.CreateTempSubdirectory("al-resume-store-");
        try { await CheckAsync(Path.Combine(directory.FullName, "resume.db")); }
        finally { directory.Delete(recursive: true); }
    }

    private static async Task CheckAsync(string path)
    {
        using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var token = budget.Token;
        var identity = new ResumeAdapterIdentity("fake-provider", "fake-integration-version", "sensitive-installation");
        var context = new ResumeContext(identity, "sensitive-profile", "sensitive-project", "sensitive-account", "domain");
        var request = new ResumeRequest(new(Guid.NewGuid(), Guid.NewGuid()), context, ResumeKind.Conversation,
            "sensitive-opaque-reference");
        var store = new ResumeSqliteStore(path);
        var scope = new ResumeAttemptScope(context, request.Kind);
        Require(await store.LookupAsync(request.Key, scope, token) is null && !File.Exists(path), "lookup cannot create storage");
        var approval = new ResumeApproval(request);
        var generation = Guid.NewGuid();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource<ResumeAdapterResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var adapter = new Adapter(identity, () => { entered.TrySetResult(); return finish.Task; });
        var contenders = Enumerable.Range(0, 20).Select(_ => Task.Run(async () =>
        {
            await gate.Task.WaitAsync(token);
            return await new ResumeCoordinator(new ResumeSqliteStore(path))
                .ResumeAsync(request, context, approval, adapter, token);
        }, token)).ToList();
        gate.SetResult();
        await entered.Task.WaitAsync(token);
        for (var index = 0; index < 19; index++)
        {
            var ready = await Task.WhenAny(contenders).WaitAsync(token);
            contenders.Remove(ready);
            Require((await ready).Status == ResumeResultStatus.InProgress, "one SQLite reservation for concurrent callers");
        }
        Require(adapter.Calls == 1, "one fake adapter effect across twenty database handles");
        finish.SetResult(new(ResumeStartOutcome.Started, generation));
        Require(await contenders.Single().WaitAsync(token) == new ResumeResult(ResumeResultStatus.Started, generation),
            "winning owner publishes completed result");

        var reopened = new ResumeCoordinator(new ResumeSqliteStore(path));
        Require(await reopened.ResumeAsync(request, context, approval, adapter, token) ==
            new ResumeResult(ResumeResultStatus.Started, generation) && adapter.Calls == 1, "completed result survives reopen");
        var otherContext = context with { ProjectId = "different-project" };
        var other = request with { Context = otherContext };
        Require((await reopened.ResumeAsync(other, otherContext, new(other), adapter, token)).Status ==
            ResumeResultStatus.ContextMismatch && adapter.Calls == 1, "stored scope blocks another project");

        var unknown = request with { Key = request.Key with { SourceGeneration = Guid.NewGuid() } };
        var ambiguous = new Adapter(identity, () => throw new IOException("lost result"));
        Require((await reopened.ResumeAsync(unknown, context, new(unknown), ambiguous, token)).Status ==
            ResumeResultStatus.Unknown, "ambiguous adapter result");
        Require((await new ResumeCoordinator(new ResumeSqliteStore(path))
            .ResumeAsync(unknown, context, new(unknown), ambiguous, token)).Status == ResumeResultStatus.Unknown &&
            ambiguous.Calls == 1, "unknown remains blocked after reopening");

        var pending = request with { Key = request.Key with { SourceGeneration = Guid.NewGuid() } };
        var abandoned = await new ResumeSqliteStore(path).ReserveAsync(pending.Key, scope, token);
        Require(abandoned.Acquired && (await new ResumeCoordinator(new ResumeSqliteStore(path))
            .ResumeAsync(pending, context, new(pending), adapter, token)).Status == ResumeResultStatus.InProgress &&
            adapter.Calls == 1, "abandoned reservation blocks another owner");
        try
        {
            await new ResumeSqliteStore(path).CompleteAsync(pending.Key,
                abandoned.Attempt with { ReservationId = Guid.NewGuid(), State = ResumeAttemptState.Unknown }, token);
            throw new InvalidOperationException("Wrong reservation ID should fail.");
        }
        catch (InvalidOperationException failure) when (failure.Message == "The resume reservation is unavailable.") { }

        Require(await store.LookupAsync(pending.Key, scope, token) == abandoned.Attempt &&
            await store.LookupAsync(pending.Key, scope with { Context = otherContext }, token) is null &&
            await store.LookupAsync(pending.Key with { SessionId = Guid.NewGuid() }, scope, token) is null,
            "read-only lookup matches the full key and scope");

        var owner = new ResumeAuthenticatedOwner(identity, Guid.NewGuid());
        var pendingQuery = new ResumeReconciliationQuery(pending, abandoned.Attempt.ReservationId);
        var pendingReceipt = new ResumeOwnerEvidence(pendingQuery, owner, ResumeStartOutcome.NotStarted);
        var wrongOwner = ResumeReconciliation.Evaluate(pending.Key, abandoned.Attempt, pendingQuery, context, owner,
            pendingReceipt with { Owner = owner with { OwnerGeneration = Guid.NewGuid() } });
        Require(wrongOwner is { Status: ResumeReconciliationStatus.EvidenceMismatch, Transition: null } &&
            await store.LookupAsync(pending.Key, scope, token) == abandoned.Attempt,
            "a receipt from another owner cannot create a durable transition");

        var otherAttempt = abandoned.Attempt with { ReservationId = Guid.NewGuid() };
        var otherQuery = pendingQuery with { ReservationId = otherAttempt.ReservationId };
        var tokenTransition = ResumeReconciliation.Evaluate(pending.Key, otherAttempt, otherQuery, context, owner,
            pendingReceipt with { Query = otherQuery }).Transition!;
        Require(!await store.TryApplyReconciliationAsync(tokenTransition, token), "store rejects another reservation token");

        var wrongScope = scope with { Context = otherContext };
        var scopedAttempt = abandoned.Attempt with { Scope = wrongScope };
        var scopedQuery = pendingQuery with { Request = pending with { Context = otherContext } };
        var scopeTransition = ResumeReconciliation.Evaluate(pending.Key, scopedAttempt, scopedQuery, otherContext, owner,
            pendingReceipt with { Query = scopedQuery }).Transition!;
        Require(!await store.TryApplyReconciliationAsync(scopeTransition, token), "store rejects another context with the same token");

        var pendingTransition = ResumeReconciliation.Evaluate(pending.Key, abandoned.Attempt, pendingQuery, context,
            owner, pendingReceipt).Transition!;
        Require(await store.TryApplyReconciliationAsync(pendingTransition, token) &&
            !await store.TryApplyReconciliationAsync(pendingTransition, token) &&
            await new ResumeSqliteStore(path).LookupAsync(pending.Key, scope, token) == pendingTransition.Completed,
            "pending-to-not-started persists and stale updates cannot overwrite it");
        Require((await reopened.ResumeAsync(pending, context, new(pending), adapter, token)).Status == ResumeResultStatus.NotStarted &&
            adapter.Calls == 1, "reconciled negative receipt does not retry the launch");

        var ambiguousAttempt = await store.LookupAsync(unknown.Key, scope, token);
        Require(ambiguousAttempt?.State == ResumeAttemptState.Unknown, "lookup can return a blocked unknown attempt");
        var unknownQuery = new ResumeReconciliationQuery(unknown, ambiguousAttempt!.ReservationId);
        var reconcileGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var races = Enumerable.Range(0, 8).Select(_ => Task.Run(async () =>
        {
            var candidate = Guid.NewGuid();
            var receipt = new ResumeOwnerEvidence(unknownQuery, owner, ResumeStartOutcome.Started, candidate);
            var transition = ResumeReconciliation.Evaluate(unknown.Key, ambiguousAttempt, unknownQuery, context, owner, receipt).Transition!;
            await reconcileGate.Task.WaitAsync(token);
            return (Candidate: candidate, Applied: await new ResumeSqliteStore(path).TryApplyReconciliationAsync(transition, token));
        }, token)).ToArray();
        reconcileGate.SetResult();
        var decisions = await Task.WhenAll(races);
        Require(decisions.Count(item => item.Applied) == 1, "competing blocked state transitions have one winner");
        var winningGeneration = decisions.Single(item => item.Applied).Candidate;
        Require(await new ResumeSqliteStore(path).LookupAsync(unknown.Key, scope, token) ==
            ambiguousAttempt with { State = ResumeAttemptState.Started, Generation = winningGeneration },
            "winning unknown-to-started transition survives reopen");
        Require(await reopened.ResumeAsync(unknown, context, new(unknown), ambiguous, token) ==
            new ResumeResult(ResumeResultStatus.Started, winningGeneration) && ambiguous.Calls == 1,
            "reopened coordinator replays the reconciled result and does not launch");

        using (var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()))
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "SELECT count(*),sum(length(scope_digest)) FROM resume_attempts";
            using var row = command.ExecuteReader();
            Require(row.Read() && row.GetInt64(0) == 3 && row.GetInt64(1) == 96, "three fixed-length scope digests");
        }
        var bytes = Encoding.ASCII.GetString(File.ReadAllBytes(path));
        Require(!bytes.Contains("sensitive-", StringComparison.Ordinal), "no raw scope IDs or resume references on disk");
        Console.WriteLine("PASS SQLite SESS-05 twenty concurrent handles, completed/unknown/abandoned reopen, scope and privacy");
        Console.WriteLine("PASS SQLite reconciliation read-only lookup, owner and scope rejection, eight-way CAS and durable replay");
    }

    private static void Require(bool condition, string check)
    {
        if (!condition) throw new InvalidOperationException(check);
    }

    private sealed class Adapter(ResumeAdapterIdentity identity, Func<Task<ResumeAdapterResult>> start) : IResumeAdapter
    {
        private int calls;
        internal int Calls => Volatile.Read(ref calls);
        public ResumeAdapterIdentity Identity { get; } = identity;
        public ResumeCapabilities Capabilities => ResumeCapabilities.Conversation;

        public Task<ResumeAdapterResult> StartAsync(ResumeRequest request, CancellationToken cancellation)
        {
            Interlocked.Increment(ref calls);
            return start();
        }
    }
}
