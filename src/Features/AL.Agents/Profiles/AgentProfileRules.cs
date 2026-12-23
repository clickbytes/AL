namespace AL.Agents;

/// <summary>Rules for names and for what two profiles may not share.</summary>
internal static class AgentProfileRules
{
    private const int MaximumNameLength = 64;

    internal static string Name(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var trimmed = name.Trim();
        return IsName(trimmed) ? trimmed : throw new ArgumentException(
            $"A profile name has 1 to {MaximumNameLength} characters and no control characters.", nameof(name));
    }

    internal static void RefuseDuplicate(IEnumerable<AgentProfile> others, AgentProfile profile)
    {
        foreach (var other in others.Where(other => other.AdapterId == profile.AdapterId))
        {
            if (string.Equals(other.Name, profile.Name, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Another profile of this agent already has this name.");
            if (SharesDirectory(other.Account, profile.Account))
                throw new InvalidOperationException("Another profile of this agent already uses this folder.");
        }
    }

    internal static bool AreConsistent(IReadOnlyList<AgentProfile> profiles) =>
        profiles.All(profile => profile.Id != Guid.Empty && IsName(profile.Name) && profile.Name == profile.Name.Trim() &&
            !string.IsNullOrWhiteSpace(profile.AdapterId)) &&
        profiles.Select(profile => profile.Id).Distinct().Count() == profiles.Count &&
        profiles.Select(profile => (profile.AdapterId, profile.Name.ToUpperInvariant())).Distinct().Count() == profiles.Count &&
        profiles.Select(profile => (profile.AdapterId, DirectoryKey(profile.Account))).Distinct().Count() == profiles.Count;

    private static bool IsName(string name) =>
        name.Length is > 0 and <= MaximumNameLength && !name.Any(char.IsControl);

    private static bool SharesDirectory(AgentAccount first, AgentAccount second) => DirectoryKey(first) == DirectoryKey(second);

    private static string DirectoryKey(AgentAccount account) =>
        ((ConfigDirectoryAccount)account).Directory.Replace('/', '\\').TrimEnd('\\').ToUpperInvariant();
}
