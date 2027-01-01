namespace AL.Desktop;

/// <summary>
/// Decides when a change of the agent states is worth calling the user back. It signals a terminal at most once for
/// each change, and nothing that was already so when the states became known.
/// </summary>
internal sealed class AgentAttention(TimeProvider clock)
{
    /// <summary>A short wait is often answered by the program itself.</summary>
    internal static readonly TimeSpan Settle = TimeSpan.FromSeconds(3);
    /// <summary>A shorter run ends while the user still remembers it.</summary>
    internal static readonly TimeSpan LongRun = TimeSpan.FromSeconds(30);
    internal static readonly TimeSpan Spacing = TimeSpan.FromSeconds(10);

    private sealed record Track(AgentStatus Status, long Since, TimeSpan Worked, bool Handled);

    private readonly Dictionary<Guid, Track> tracks = [];
    private bool known;
    private long? signalled;

    /// <param name="reported">All reported states, or null while they are unknown.</param>
    /// <param name="viewed">The terminal in the active pane of the active window.</param>
    /// <returns>The terminal to signal now.</returns>
    internal Guid? Next(IReadOnlyDictionary<Guid, AgentStatus>? reported, Guid? viewed, bool enabled)
    {
        if (reported is null)
        {
            tracks.Clear();
            known = false;
            return null;
        }
        var now = clock.GetTimestamp();
        foreach (var gone in tracks.Keys.Where(id => !reported.ContainsKey(id)).ToArray()) tracks.Remove(gone);
        foreach (var (id, status) in reported)
        {
            var previous = tracks.GetValueOrDefault(id);
            var track = previous is not null && previous.Status.State == status.State &&
                previous.Status.ChangedUtcTicks == status.ChangedUtcTicks
                    ? previous : new Track(status, now, Worked(previous, now), Handled: !known);
            if (id == viewed || !enabled) track = track with { Handled = true };
            tracks[id] = track;
        }
        known = true;

        var due = new List<KeyValuePair<Guid, Track>>();
        foreach (var item in tracks.Where(item => !item.Value.Handled).ToArray())
            switch (item.Value.Status.State)
            {
                case AgentDisplayState.Waiting or AgentDisplayState.Failed
                    when clock.GetElapsedTime(item.Value.Since, now) >= Settle:
                    due.Add(item);
                    break;
                case AgentDisplayState.Done when item.Value.Worked >= LongRun:
                    due.Add(item);
                    break;
                case AgentDisplayState.Done:
                    tracks[item.Key] = item.Value with { Handled = true };
                    break;
            }
        // A terminal that has to wait for the spacing stays due while its state lasts.
        if (due.Count == 0 || signalled is { } last && clock.GetElapsedTime(last, now) < Spacing) return null;
        var (session, chosen) = due.OrderByDescending(item => item.Value.Status.State)
            .ThenBy(item => item.Value.Status.ChangedUtcTicks).First();
        tracks[session] = chosen with { Handled = true };
        signalled = now;
        return session;
    }

    // The working time of one run. Waiting inside it does not count, and it ends with Done or Failed.
    private TimeSpan Worked(Track? previous, long now) => previous?.Status.State switch
    {
        AgentDisplayState.Working => previous.Worked + clock.GetElapsedTime(previous.Since, now),
        AgentDisplayState.Waiting => previous.Worked,
        _ => TimeSpan.Zero
    };
}
