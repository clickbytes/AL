namespace AL.Discovery;

[Flags]
public enum ResumeCapabilities { None = 0, Conversation = 1, Checkpoint = 2 }

public enum ResumeKind { Conversation, Checkpoint }

public sealed record ResumeAdapterIdentity(string Id, string IntegrationVersion, string InstallationId);

public sealed record ResumeContext(ResumeAdapterIdentity Adapter, string ProfileId, string ProjectId,
    string AccountId, string ResourceDomainId);

public readonly record struct ResumeAttemptKey(Guid SessionId, Guid SourceGeneration);

public sealed record ResumeRequest(ResumeAttemptKey Key, ResumeContext Context, ResumeKind Kind, string Reference);

public sealed record ResumeApproval(ResumeRequest ApprovedRequest);

public enum ResumeStartOutcome { Unknown, Started, NotStarted }

public readonly record struct ResumeAdapterResult(ResumeStartOutcome Outcome, Guid? Generation = null);

public interface IResumeAdapter
{
    ResumeAdapterIdentity Identity { get; }
    ResumeCapabilities Capabilities { get; }
    Task<ResumeAdapterResult> StartAsync(ResumeRequest request, CancellationToken cancellation);
}

public enum ResumeResultStatus
{
    ApprovalRequired, ContextMismatch, Unsupported, InProgress, Started, NotStarted, Unknown,
}

public readonly record struct ResumeResult(ResumeResultStatus Status, Guid? Generation = null);

public sealed class ResumeCoordinator(IResumeAttemptStore attempts)
{
    public async Task<ResumeResult> ResumeAsync(ResumeRequest request, ResumeContext current, ResumeApproval? approval,
        IResumeAdapter adapter, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(adapter);
        cancellation.ThrowIfCancellationRequested();
        if (approval?.ApprovedRequest != request) return new(ResumeResultStatus.ApprovalRequired);
        if (request.Context != current || current.Adapter != adapter.Identity ||
            string.IsNullOrWhiteSpace(current.ProfileId) || string.IsNullOrWhiteSpace(current.ProjectId) ||
            string.IsNullOrWhiteSpace(current.AccountId) || string.IsNullOrWhiteSpace(current.ResourceDomainId))
            return new(ResumeResultStatus.ContextMismatch);

        var supported = request.Kind switch
        {
            ResumeKind.Conversation => ResumeCapabilities.Conversation,
            ResumeKind.Checkpoint => ResumeCapabilities.Checkpoint,
            _ => ResumeCapabilities.None,
        };
        if (supported == ResumeCapabilities.None || !adapter.Capabilities.HasFlag(supported) ||
            request.Key.SessionId == Guid.Empty || request.Key.SourceGeneration == Guid.Empty ||
            string.IsNullOrWhiteSpace(request.Reference))
            return new(ResumeResultStatus.Unsupported);

        var scope = new ResumeAttemptScope(current, request.Kind);
        var reservation = await attempts.ReserveAsync(request.Key, scope, cancellation).ConfigureAwait(false);
        if (!reservation.ScopeMatches || reservation.Attempt.Scope != scope) return new(ResumeResultStatus.ContextMismatch);
        if (!reservation.Acquired) return ToResult(reservation.Attempt);

        var outcome = ResumeAttemptState.NotStarted;
        Guid? generation = null;
        if (!cancellation.IsCancellationRequested)
        {
            try
            {
                var result = await adapter.StartAsync(request, cancellation).ConfigureAwait(false);
                (outcome, generation) = result switch
                {
                    { Outcome: ResumeStartOutcome.Started, Generation: { } fresh }
                        when fresh != Guid.Empty && fresh != request.Key.SourceGeneration =>
                            (ResumeAttemptState.Started, (Guid?)fresh),
                    { Outcome: ResumeStartOutcome.NotStarted, Generation: null } => (ResumeAttemptState.NotStarted, null),
                    _ => (ResumeAttemptState.Unknown, null),
                };
            }
            catch (Exception)
            {
                // The adapter might have started a generation before reporting failure.
                outcome = ResumeAttemptState.Unknown;
            }
        }

        var completed = reservation.Attempt with { State = outcome, Generation = generation };
        try
        {
            await attempts.CompleteAsync(request.Key, completed, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // A committed reservation remains a barrier even when finalization cannot be confirmed.
            return new(ResumeResultStatus.Unknown);
        }
        return ToResult(completed);
    }

    private static ResumeResult ToResult(ResumeAttempt attempt) => attempt.State switch
    {
        ResumeAttemptState.Reserved => new(ResumeResultStatus.InProgress),
        ResumeAttemptState.Started => new(ResumeResultStatus.Started, attempt.Generation),
        ResumeAttemptState.NotStarted => new(ResumeResultStatus.NotStarted),
        _ => new(ResumeResultStatus.Unknown),
    };
}
