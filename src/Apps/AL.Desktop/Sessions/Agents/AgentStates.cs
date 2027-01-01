using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>
/// The agent state of each terminal, as the connected hosts last reported it. All windows share it. UI thread only.
/// </summary>
internal sealed class AgentStates
{
    // One entry per window that reads the list. Without any, the states are unknown.
    private readonly Dictionary<object, SessionProgram[]> sources = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Guid, long> seen = [];
    private Dictionary<Guid, AgentStatus> merged = [];

    internal static AgentStates Shared => AppServices.Current.AgentStates;

    internal event Action? Changed;

    /// <summary>All reported states, also the finished ones the user has seen. Null while unknown.</summary>
    internal IReadOnlyDictionary<Guid, AgentStatus>? Reported => sources.Count > 0 ? merged : null;

    /// <summary>What the terminal shows now. A finished run shows nothing once the user has seen it.</summary>
    internal AgentStatus? Find(Guid session) => merged.GetValueOrDefault(session) is { } status &&
        !(status.State == AgentDisplayState.Done && seen.GetValueOrDefault(session, -1) == status.ChangedUtcTicks)
            ? status : null;

    internal AgentStatus? Urgent(IEnumerable<Guid> sessions) => AgentStatus.Urgent(sessions.Select(Find));

    /// <summary>The terminals that wait for the user, the longest waiting first.</summary>
    internal IReadOnlyList<Guid> Waiting() => merged.Where(item => item.Value.State == AgentDisplayState.Waiting)
        .OrderBy(item => item.Value.ChangedUtcTicks).ThenBy(item => item.Key).Select(item => item.Key).ToArray();

    /// <param name="source">The reader of the list. It replaces only what it reported before.</param>
    /// <param name="programs">Null when the reader no longer knows the states.</param>
    internal void Report(object source, IReadOnlyList<SessionProgram>? programs)
    {
        var known = sources.Count > 0;
        if (programs is null)
        {
            if (!sources.Remove(source)) return;
        }
        else sources[source] = [.. programs];
        var next = new Dictionary<Guid, AgentStatus>();
        foreach (var program in sources.Values.SelectMany(list => list))
            if (AgentStatus.From(program.Report) is { } status &&
                (!next.TryGetValue(program.SessionId, out var other) || other.ChangedUtcTicks < status.ChangedUtcTicks))
                next[program.SessionId] = status;
        var same = next.Count == merged.Count && next.All(item => merged.GetValueOrDefault(item.Key) == item.Value);
        merged = next;
        if (!same || known != sources.Count > 0) Changed?.Invoke();
    }

    internal void MarkSeen(Guid session)
    {
        if (Find(session) is not { State: AgentDisplayState.Done } status) return;
        seen[session] = status.ChangedUtcTicks;
        Changed?.Invoke();
    }
}
