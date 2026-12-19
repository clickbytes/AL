namespace AL.Discovery;

public enum ResumeAttemptState { Reserved = 0, Started = 1, NotStarted = 2, Unknown = 3 }

public sealed record ResumeAttemptScope(ResumeContext Context, ResumeKind Kind);

public sealed record ResumeAttempt(Guid ReservationId, ResumeAttemptScope Scope, ResumeAttemptState State,
    Guid? Generation = null);

public readonly record struct ResumeReservation(bool Acquired, ResumeAttempt Attempt, bool ScopeMatches = true);

public interface IResumeAttemptStore
{
    // Atomically create a reservation for a new key or return the existing attempt.
    // After any acquired reservation, a future caller must see at least Reserved.
    ValueTask<ResumeReservation> ReserveAsync(ResumeAttemptKey key, ResumeAttemptScope scope, CancellationToken cancellation);

    // Complete only the matching outstanding reservation. The conversation/checkpoint reference is not persisted.
    ValueTask CompleteAsync(ResumeAttemptKey key, ResumeAttempt completed, CancellationToken cancellation);
}

public sealed class InMemoryResumeAttemptStore : IResumeAttemptStore
{
    private readonly Dictionary<ResumeAttemptKey, ResumeAttempt> attempts = [];

    public ValueTask<ResumeReservation> ReserveAsync(ResumeAttemptKey key, ResumeAttemptScope scope,
        CancellationToken cancellation)
    {
        lock (attempts)
        {
            cancellation.ThrowIfCancellationRequested();
            if (attempts.TryGetValue(key, out var existing)) return ValueTask.FromResult(new ResumeReservation(false, existing));
            var reservation = new ResumeAttempt(Guid.NewGuid(), scope, ResumeAttemptState.Reserved);
            attempts.Add(key, reservation);
            return ValueTask.FromResult(new ResumeReservation(true, reservation));
        }
    }

    public ValueTask CompleteAsync(ResumeAttemptKey key, ResumeAttempt completed, CancellationToken cancellation)
    {
        lock (attempts)
        {
            cancellation.ThrowIfCancellationRequested();
            if (!attempts.TryGetValue(key, out var reserved) || reserved.State != ResumeAttemptState.Reserved ||
                reserved.ReservationId != completed.ReservationId || reserved.Scope != completed.Scope ||
                completed.State == ResumeAttemptState.Reserved)
                throw new InvalidOperationException("The resume reservation is unavailable.");
            attempts[key] = completed;
        }
        return ValueTask.CompletedTask;
    }
}
