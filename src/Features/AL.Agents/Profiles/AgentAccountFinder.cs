namespace AL.Agents;

/// <summary>An account folder on this computer that has no profile yet.</summary>
/// <param name="IsDefault">The CLI also uses this folder when it is started outside AL.</param>
public sealed record FoundAgentAccount(string AdapterId, string Directory, string SuggestedName, bool IsDefault);

/// <summary>
/// Looks for account folders in the few places where the CLIs, their users and AL keep them. It compares names
/// only: no file is opened and no CLI is started.
/// </summary>
public sealed class AgentAccountFinder(string home, Func<string, string?> variable)
{
    private const int MaximumFolders = 64;
    private static readonly EnumerationOptions Folders = new()
        { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint, MatchType = MatchType.Simple };

    /// <summary>Searches the profile of the current user. A test instance searches only its own folder.</summary>
    public static AgentAccountFinder ForCurrentUser() => AgentProfileLocation.TestFolder() is { } test
        ? new(test, _ => null)
        : new(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetEnvironmentVariable);

    /// <summary>
    /// Where AL suggests to create accounts. Folders in the user profile are closed to other users of the computer.
    /// </summary>
    public string NewAccountParent(IAgentAdapter adapter)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        return Path.Combine(home, ".al", "accounts", adapter.Id);
    }

    /// <summary>Returns the folders of every adapter that no known profile of that adapter uses.</summary>
    public IReadOnlyList<FoundAgentAccount> Find(AgentCatalog catalog, IReadOnlyList<AgentProfile> known)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(known);
        var found = new List<FoundAgentAccount>();
        foreach (var adapter in catalog.Adapters)
        {
            var own = known.Where(profile => profile.AdapterId == adapter.Id).ToArray();
            var folders = own.Select(profile => (profile.Account as ConfigDirectoryAccount)?.Directory)
                .OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
            var names = own.Select(profile => profile.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var (path, name) in Candidates(adapter))
            {
                if (AgentProfileDirectory.Normalize(path) is not { } folder || folders.Contains(folder) ||
                    !AgentProfileDirectory.IsAvailable(folder) ||
                    !adapter.AccountEntries.Any(entry => Path.Exists(Path.Combine(folder, entry)))) continue;
                folders.Add(folder);
                found.Add(new(adapter.Id, folder, Unused(name, names), IsDefault(adapter, folder)));
            }
        }
        return found;
    }

    private bool IsDefault(IAgentAdapter adapter, string folder) =>
        string.Equals(folder, Path.Combine(home, adapter.DefaultFolder), StringComparison.OrdinalIgnoreCase);

    private IEnumerable<(string Path, string Name)> Candidates(IAgentAdapter adapter)
    {
        yield return (Path.Combine(home, adapter.DefaultFolder), "Default");
        // Folders such as ".claude-work" beside the default one.
        foreach (var path in Below(home, adapter.DefaultFolder + "*"))
        {
            var suffix = Path.GetFileName(path)[adapter.DefaultFolder.Length..];
            if (suffix.Length > 1 && suffix[0] is '-' or '_' or '.') yield return (path, suffix[1..]);
        }
        foreach (var name in adapter.EnvironmentFor(new ConfigDirectoryAccount(@"C:\account")).Set.Keys)
            if (variable(name) is { Length: > 0 } path) yield return (path, Path.GetFileName(path.TrimEnd('\\', '/')).TrimStart('.'));
        // Accounts that AL created and that were detached later.
        foreach (var path in Below(NewAccountParent(adapter), "*")) yield return (path, Path.GetFileName(path));
    }

    private static string[] Below(string folder, string pattern)
    {
        try
        {
            return [.. Directory.EnumerateDirectories(folder, pattern, Folders).Take(MaximumFolders)
                .Order(StringComparer.OrdinalIgnoreCase)];
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { return []; }
    }

    private static string Unused(string name, HashSet<string> taken)
    {
        // Leaves room for a number within the longest allowed name.
        var start = name.Length == 0 ? "Account" : char.ToUpperInvariant(name[0]) + name[1..Math.Min(name.Length, 58)].TrimEnd();
        var result = start;
        for (var number = 2; !taken.Add(result); number++) result = $"{start} {number}";
        return result;
    }
}
