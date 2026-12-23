namespace AL.Agents;

/// <param name="Overrides">Names of the settings that override the login.</param>
/// <param name="Unreadable">The settings file exists, but it could not be checked.</param>
public sealed record AgentLoginSettings(IReadOnlyList<string> Overrides, bool Unreadable = false)
{
    private const int MaximumBytes = 1024 * 1024;

    private static AgentLoginSettings None { get; } = new([]);
    private static AgentLoginSettings Failed { get; } = new([], Unreadable: true);

    /// <summary>
    /// Reads the one settings file that the adapter names inside the profile directory. It follows no reparse
    /// point and keeps nothing of the text.
    /// </summary>
    public static AgentLoginSettings Read(IAgentAdapter adapter, AgentAccount account)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        ArgumentNullException.ThrowIfNull(account);
        if (adapter.SettingsFile is not { } name) return None;
        if (account is not ConfigDirectoryAccount profile || !AgentProfileDirectory.IsAvailable(profile.Directory) ||
            Path.IsPathRooted(name) || name.Contains(':') || name.Split('\\', '/').Contains("..")) return Failed;
        try
        {
            var path = Path.Combine(profile.Directory, name);
            if (Path.GetDirectoryName(name) is { Length: > 0 } &&
                !AgentProfileDirectory.IsAvailable(Path.GetDirectoryName(path))) return Failed;
            if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) return Failed;
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (input.Length > MaximumBytes) return Failed;
            using var reader = new StreamReader(input);
            return adapter.ReadLoginOverrides(reader.ReadToEnd()) is { } found ? new(found) : Failed;
        }
        catch (Exception failure) when (failure is FileNotFoundException or DirectoryNotFoundException) { return None; }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { return Failed; }
    }
}
