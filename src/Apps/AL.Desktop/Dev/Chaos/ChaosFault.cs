namespace AL.Desktop;

// A fault that stays on for a fixed time. The clock is injectable so the window logic can be tested.
internal sealed class ChaosFault(Func<DateTime>? clock = null)
{
    private readonly Func<DateTime> now = clock ?? (() => DateTime.UtcNow);
    private DateTime until;

    internal bool IsActive => now() < until;

    internal void Start(TimeSpan duration) => until = now() + duration;

    internal void Clear() => until = default;
}
