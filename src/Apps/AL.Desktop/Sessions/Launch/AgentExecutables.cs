using AL.Agents;
using AL.Discovery;

namespace AL.Desktop;

// Joins adapter knowledge with discovery, which do not reference each other.
internal static class AgentExecutables
{
    /// <summary>Returns the native file that can be reviewed for an entry, or null.</summary>
    internal static CliCandidate? Launchable(CliCandidate entry)
    {
        if (entry.CanRequestApproval) return entry;
        return AgentCatalog.BuiltIn.Find(entry.ProviderId) is { } agent && Names(agent, entry.FullPath)
            ? PackagedExecutableResolver.Resolve(entry, agent.PackagedExecutables) : null;
    }

    /// <summary>Describes a file that the user chose. A wrapper named after a known agent belongs to that agent.</summary>
    internal static CliCandidate? Chosen(string path)
    {
        var chosen = CliDiscovery.ManualCandidate("generic", path);
        if (chosen is not { FileKind: CliFileKind.Wrapper }) return chosen;
        var agent = AgentCatalog.BuiltIn.Adapters.FirstOrDefault(agent => Names(agent, chosen.FullPath));
        return agent is null ? chosen : CliDiscovery.ManualCandidate(agent.Id, chosen.FullPath);
    }

    private static bool Names(IAgentAdapter agent, string path) =>
        string.Equals(Path.GetFileNameWithoutExtension(path), agent.ExecutableName, StringComparison.OrdinalIgnoreCase);
}
