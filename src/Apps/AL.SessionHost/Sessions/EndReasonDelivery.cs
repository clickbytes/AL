namespace AL.SessionHost;

/// <summary>Which clients have read why a session ended, and how long the others are waited for.</summary>
internal sealed class EndReasonDelivery(TimeProvider clock)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(3);
    private readonly HashSet<Guid> told = [];
    private long? waitingSince;

    internal void Told(Guid client) => told.Add(client);

    internal bool Knows(Guid client) => told.Contains(client);

    /// <summary>The time counts from the first call, which the reaper makes when it finds the session ended.</summary>
    internal bool Overdue => clock.GetElapsedTime(waitingSince ??= clock.GetTimestamp()) >= Wait;
}
