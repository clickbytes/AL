using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>
/// The agent profile of each live session, as the host last reported it. All windows share it. UI thread only.
/// </summary>
internal sealed class AgentSessionProfiles
{
    private Dictionary<Guid, Guid> profiles = [];

    internal static AgentSessionProfiles Shared { get; } = new();

    internal event Action? Changed;

    internal Guid? Find(Guid sessionId) => profiles.TryGetValue(sessionId, out var profile) ? profile : null;

    /// <summary>The profiles that live sessions use.</summary>
    internal IEnumerable<Guid> Values => profiles.Values;

    internal void Replace(IReadOnlyList<SessionProfile> reported)
    {
        ArgumentNullException.ThrowIfNull(reported);
        var next = reported.ToDictionary(item => item.SessionId, item => item.ProfileId);
        if (next.Count == profiles.Count && next.All(item => profiles.TryGetValue(item.Key, out var known) && known == item.Value)) return;
        profiles = next;
        Changed?.Invoke();
    }
}
