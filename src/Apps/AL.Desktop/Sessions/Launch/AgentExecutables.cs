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

    /// <summary>
    /// Describes a file that the user chose. One named after a known agent belongs to that agent, so that both ways to
    /// approve it remember the same provider.
    /// </summary>
    internal static CliCandidate? Chosen(string path)
    {
        var chosen = CliDiscovery.ManualCandidate("generic", path);
        if (chosen is null) return null;
        var agent = AgentCatalog.BuiltIn.Adapters.FirstOrDefault(agent => Names(agent, chosen.FullPath));
        return agent is null ? chosen : CliDiscovery.ManualCandidate(agent.Id, chosen.FullPath);
    }

    /// <summary>The first file on PATH that can be reviewed for this agent, in the order Windows searches.</summary>
    internal static CliCandidate? Find(IAgentAdapter adapter, IEnumerable<string> pathEntries,
        IEnumerable<string> pathExtensions) => CliDiscovery.Scan(pathEntries, pathExtensions)
        .Where(entry => entry.ProviderId == adapter.Id).Select(Launchable).FirstOrDefault(entry => entry is not null);

    /// <summary>
    /// The file to start this agent with: the one on PATH, otherwise the newest approved one that is still there.
    /// It grants no approval, so the file still has to be compared with what was confirmed.
    /// </summary>
    internal static CliCandidate? Find(IAgentAdapter adapter, IEnumerable<string> pathEntries,
        IEnumerable<string> pathExtensions, Func<RememberedApprovals> remembered) =>
        Find(adapter, pathEntries, pathExtensions) ?? remembered().ApprovedPaths(adapter.Id)
            .Select(path => ForAdapter(adapter, path)).FirstOrDefault(entry => entry is not null);

    /// <summary>A file chosen by hand belongs to an agent only when it carries the agent's executable name.</summary>
    internal static CliCandidate? ForAdapter(IAgentAdapter adapter, string path) =>
        Names(adapter, path) && CliDiscovery.ManualCandidate(adapter.Id, path) is { } entry ? Launchable(entry) : null;

    private static bool Names(IAgentAdapter agent, string path) =>
        string.Equals(Path.GetFileNameWithoutExtension(path), agent.ExecutableName, StringComparison.OrdinalIgnoreCase);
}
