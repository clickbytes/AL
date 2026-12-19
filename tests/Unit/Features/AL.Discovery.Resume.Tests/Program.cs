using AL.Discovery;

var identity = new ResumeAdapterIdentity("fake", "1", "fixture");
var context = new ResumeContext(identity, "profile", "project", "account", "domain");
var request = new ResumeRequest(new(Guid.NewGuid(), Guid.NewGuid()), context, ResumeKind.Conversation, "conversation-id");
var approval = new ResumeApproval(request);
var attempts = new InMemoryResumeAttemptStore();
var coordinator = new ResumeCoordinator(attempts);
var replacement = new ResumeCoordinator(attempts);
var generation = Guid.NewGuid();
var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var complete = new TaskCompletionSource<ResumeAdapterResult>(TaskCreationOptions.RunContinuationsAsynchronously);
var adapter = new FakeAdapter(identity, ResumeCapabilities.Conversation, (received, _) =>
{
    Require(received == request, "adapter receives approved reference and context");
    entered.TrySetResult();
    return complete.Task;
});

Require((await coordinator.ResumeAsync(request, context, null, adapter)).Status == ResumeResultStatus.ApprovalRequired,
    "no approval");
Require((await coordinator.ResumeAsync(request with { Reference = "other" }, context, approval, adapter)).Status ==
    ResumeResultStatus.ApprovalRequired, "approval binds the saved reference");
Require((await coordinator.ResumeAsync(request, context with { ProjectId = "other" }, approval, adapter)).Status ==
    ResumeResultStatus.ContextMismatch, "project mismatch");
Require((await coordinator.ResumeAsync(request, context with { AccountId = "other" }, approval, adapter)).Status ==
    ResumeResultStatus.ContextMismatch, "account mismatch");
Require((await coordinator.ResumeAsync(request, context, approval,
    new FakeAdapter(identity with { IntegrationVersion = "later" }, ResumeCapabilities.Conversation,
        (_, _) => throw new InvalidOperationException()))).Status == ResumeResultStatus.ContextMismatch, "adapter upgrade mismatch");
var checkpoint = request with { Kind = ResumeKind.Checkpoint };
Require((await coordinator.ResumeAsync(checkpoint, context, new(checkpoint), adapter)).Status == ResumeResultStatus.Unsupported,
    "conversation support does not grant checkpoint support");
Require(adapter.Calls == 0, "denied requests have no effect or reservation");

var first = Task.Run(() => coordinator.ResumeAsync(request, context, approval, adapter));
await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
var contenders = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ =>
    Task.Run(() => replacement.ResumeAsync(request, context, approval, adapter)))).WaitAsync(TimeSpan.FromSeconds(5));
Require(contenders.All(result => result.Status == ResumeResultStatus.InProgress) && adapter.Calls == 1,
    "duplicate requests cannot start another generation");
complete.SetResult(new(ResumeStartOutcome.Started, generation));
Require(await first == new ResumeResult(ResumeResultStatus.Started, generation), "first attempt returns actual generation");
Require(await replacement.ResumeAsync(request, context, approval, adapter) ==
    new ResumeResult(ResumeResultStatus.Started, generation) && adapter.Calls == 1, "completed result is replayed");

var unknown = request with { Key = request.Key with { SourceGeneration = Guid.NewGuid() } };
var ambiguous = new FakeAdapter(identity, ResumeCapabilities.Conversation,
    (_, _) => throw new IOException("lost result"));
for (var index = 0; index < 2; index++)
    Require((await replacement.ResumeAsync(unknown, context, new(unknown), ambiguous)).Status == ResumeResultStatus.Unknown,
        "unknown outcome blocks retry");
Require(ambiguous.Calls == 1, "ambiguous effect attempted once");

var lost = request with { Key = request.Key with { SourceGeneration = Guid.NewGuid() } };
var lostStore = new LostCompletionStore();
var mightStart = new FakeAdapter(identity, ResumeCapabilities.Conversation,
    (_, _) => Task.FromResult(new ResumeAdapterResult(ResumeStartOutcome.Started, Guid.NewGuid())));
Require((await new ResumeCoordinator(lostStore).ResumeAsync(lost, context, new(lost), mightStart)).Status ==
    ResumeResultStatus.Unknown, "lost completion is reported as unknown");
Require((await new ResumeCoordinator(lostStore).ResumeAsync(lost, context, new(lost), mightStart)).Status ==
    ResumeResultStatus.InProgress && mightStart.Calls == 1, "durable reservation blocks after a completion failure");
Console.WriteLine("PASS SESS-05 fake adapter approval, context, concurrent reservation, successful replay and unknown outcome");
await ResumeReconciliationChecks.RunAsync();

static void Require(bool condition, string check)
{
    if (!condition) throw new InvalidOperationException(check);
}

internal sealed class FakeAdapter(ResumeAdapterIdentity identity, ResumeCapabilities capabilities,
    Func<ResumeRequest, CancellationToken, Task<ResumeAdapterResult>> start) : IResumeAdapter
{
    private int calls;
    internal int Calls => Volatile.Read(ref calls);
    public ResumeAdapterIdentity Identity { get; } = identity;
    public ResumeCapabilities Capabilities { get; } = capabilities;

    public Task<ResumeAdapterResult> StartAsync(ResumeRequest request, CancellationToken cancellation)
    {
        Interlocked.Increment(ref calls);
        return start(request, cancellation);
    }
}

internal sealed class LostCompletionStore : IResumeAttemptStore
{
    private readonly InMemoryResumeAttemptStore store = new();

    public ValueTask<ResumeReservation> ReserveAsync(ResumeAttemptKey key, ResumeAttemptScope scope,
        CancellationToken cancellation) => store.ReserveAsync(key, scope, cancellation);

    public ValueTask CompleteAsync(ResumeAttemptKey key, ResumeAttempt completed, CancellationToken cancellation) =>
        ValueTask.FromException(new IOException("storage unavailable"));
}
