using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>
/// The agent profile of each live session, as the host last reported it. All windows share it. UI thread only.
/// </summary>
internal sealed class AgentSessionProfiles
{
    private Dictionary<Guid, Guid> profiles = [];
    // Session IDs are never reused, so an entry stays true after its session is gone.
    private readonly Dictionary<Guid, Guid> seen = [];

    internal static AgentSessionProfiles Shared => AppServices.Current.SessionProfiles;

    internal event Action? Changed;

    internal Guid? Find(Guid sessionId) => profiles.TryGetValue(sessionId, out var profile) ? profile : null;

    /// <summary>The profiles that live sessions use.</summary>
    internal IEnumerable<Guid> Values => profiles.Values;

    /// <summary>
    /// The profile the session had, also after it ended or its host went away. Only for what a layout saves.
    /// </summary>
    internal Guid? LastKnown(Guid sessionId) => seen.TryGetValue(sessionId, out var profile) ? profile : null;

    /// <summary>Records a session that this Desktop started, before the host has reported it.</summary>
    internal void Remember(Guid sessionId, Guid profileId) => seen[sessionId] = profileId;

    internal void Replace(IReadOnlyList<SessionProfile> reported)
    {
        ArgumentNullException.ThrowIfNull(reported);
        var next = reported.ToDictionary(item => item.SessionId, item => item.ProfileId);
        foreach (var (session, profile) in next) seen[session] = profile;
        if (next.Count == profiles.Count && next.All(item => profiles.TryGetValue(item.Key, out var known) && known == item.Value)) return;
        profiles = next;
        Changed?.Invoke();
    }
}
