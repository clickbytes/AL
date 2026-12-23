using System.Security;

namespace AL.Agents;

/// <param name="Overrides">Names of the settings of the account, or of the project, that override the login.</param>
/// <param name="Unreadable">Such a settings file exists, but it could not be checked.</param>
public sealed record AgentLoginSettings(IReadOnlyList<string> Overrides, bool Unreadable = false)
{
    private const int MaximumBytes = 1024 * 1024;

    /// <summary>Names of the managed settings of this computer that override the login.</summary>
    public IReadOnlyList<string> ManagedOverrides { get; init; } = [];

    /// <summary>Managed settings exist, but they could not be checked.</summary>
    public bool ManagedUnreadable { get; init; }

    /// <summary>The findings of the account folder and of the managed settings.</summary>
    public static AgentLoginSettings Read(IAgentAdapter adapter, AgentAccount account, AgentMachineSettings? machine = null)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        ArgumentNullException.ThrowIfNull(account);
        machine ??= AgentMachineSettings.Current;
        var folder = account is ConfigDirectoryAccount profile && AgentProfileDirectory.IsAvailable(profile.Directory)
            ? profile.Directory : null;
        var own = Collect(adapter, AgentSettingsScope.Account, folder, machine);
        var managed = Collect(adapter, AgentSettingsScope.Managed, machine.Folder, machine);
        // An account folder that is gone or redirected was not checked.
        return new(own.Names, own.Failed || folder is null &&
            adapter.SettingsSources.Any(source => source.Scope == AgentSettingsScope.Account))
        { ManagedOverrides = managed.Names, ManagedUnreadable = managed.Failed };
    }

    /// <summary>The findings of the project files that the CLI reads when it starts in the folder.</summary>
    public static AgentLoginSettings ReadProject(IAgentAdapter adapter, string folder)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        ArgumentNullException.ThrowIfNull(folder);
        var found = Collect(adapter, AgentSettingsScope.Project, folder, null);
        return new(found.Names, found.Failed);
    }

    private static (IReadOnlyList<string> Names, bool Failed) Collect(IAgentAdapter adapter, AgentSettingsScope scope,
        string? root, AgentMachineSettings? machine)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var failed = false;
        var exists = false;
        foreach (var source in adapter.SettingsSources.Where(source => source.Scope == scope))
        {
            if (source.OnlyWithoutOthers && (exists || failed)) continue;
            try
            {
                foreach (var text in Texts(source.Place, root, machine))
                {
                    exists = true;
                    var found = text is null ? null : source.Find(text);
                    if (found is null) failed = true;
                    // The declared spelling is kept, never the string that came out of the text.
                    else names.UnionWith(source.Names.Where(found.Contains));
                }
            }
            catch (Exception failure) when (failure is IOException or InvalidDataException or UnauthorizedAccessException
                or SecurityException or ArgumentException or NotSupportedException)
            { failed = true; }
        }
        return ([.. names.Order(StringComparer.Ordinal)], failed);
    }

    // A missing place gives no text. A text that is refused is null.
    private static IEnumerable<string?> Texts(AgentSettingsPlace place, string? root, AgentMachineSettings? machine)
    {
        switch (place)
        {
            case AgentSettingsRegistryValue value:
                if (machine?.ReadRegistry(value.Hive, value.Key, value.Name) is { } text)
                    yield return text.Length > MaximumBytes ? null : text;
                break;
            case AgentSettingsFile file when root is not null:
                if (Locate(root, file.Path) is { } path) yield return ReadFile(path);
                break;
            case AgentSettingsFolder folder when root is not null:
                if (Locate(root, folder.Path) is not { } directory) break;
                if ((File.GetAttributes(directory) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) !=
                    FileAttributes.Directory) { yield return null; break; }
                foreach (var entry in Directory.GetFileSystemEntries(directory))
                {
                    var name = Path.GetFileName(entry);
                    if (!name.StartsWith('.') && name.EndsWith(folder.Extension, StringComparison.OrdinalIgnoreCase))
                        yield return ReadFile(entry);
                }
                break;
        }
    }

    // The full path inside the root, or null when nothing is there. No folder on the way may be a reparse point.
    private static string? Locate(string root, string relative)
    {
        var parts = relative.Split('\\', '/');
        if (!Path.IsPathFullyQualified(root) || Path.IsPathRooted(relative) || relative.Contains(':') ||
            parts.Contains("..")) throw new ArgumentException("The settings path is not acceptable.", nameof(relative));
        var path = root;
        try
        {
            foreach (var part in parts[..^1])
            {
                path = Path.Combine(path, part);
                if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) !=
                    FileAttributes.Directory) throw new IOException("A folder of the settings is redirected or a file.");
            }
            path = Path.Combine(path, parts[^1]);
            _ = File.GetAttributes(path);
            return path;
        }
        catch (Exception failure) when (failure is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    private static string? ReadFile(string path)
    {
        if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) return null;
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (input.Length > MaximumBytes) return null;
        using var reader = new StreamReader(input);
        return reader.ReadToEnd();
    }
}
