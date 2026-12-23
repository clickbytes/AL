using AL.Agents;

namespace AL.Desktop;

/// <param name="Executable">The file that AL would ask to approve, or null when there is none.</param>
internal sealed record AgentInstallation(string AdapterId, string AgentName, string? Executable);

/// <summary>What the accounts page found on this computer, besides the saved accounts.</summary>
internal sealed record AgentDiscovery(IReadOnlyList<FoundAgentAccount> Accounts, IReadOnlyList<AgentInstallation> Installations)
{
    internal static AgentDiscovery Nothing { get; } = new([], []);

    /// <summary>Looks at names of files and folders and starts nothing. Tests replace it.</summary>
    internal static Func<AgentCatalog, IReadOnlyList<AgentProfile>, AgentDiscovery> Search { get; set; } = (catalog, known) =>
    {
        var path = DiscoveryController.PathEntries();
        var extensions = DiscoveryController.PathExtensions();
        return new(AgentAccountFinder.ForCurrentUser().Find(catalog, known),
            [.. catalog.Adapters.Select(adapter => new AgentInstallation(adapter.Id, adapter.DisplayName,
                AgentExecutables.Find(adapter, path, extensions, RememberedApprovals.Open)?.FullPath))]);
    };
}
