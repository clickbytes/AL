using Microsoft.Win32;

namespace AL.Agents;

/// <summary>Where the managed settings of this computer are. Tests give substitutes.</summary>
/// <param name="Folder">The folder that managed file paths are relative to.</param>
/// <param name="ReadRegistry">
/// Returns the text of a registry value, or null when there is none. It throws when the value cannot be read.
/// </param>
public sealed record AgentMachineSettings(string Folder, Func<AgentRegistryHive, string, string, string?> ReadRegistry)
{
    public static AgentMachineSettings Current { get; } =
        new(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), ReadValue);

    private static string? ReadValue(AgentRegistryHive hive, string key, string name)
    {
        if (!OperatingSystem.IsWindows()) return null;
        using var root = RegistryKey.OpenBaseKey(
            hive == AgentRegistryHive.CurrentUser ? RegistryHive.CurrentUser : RegistryHive.LocalMachine, RegistryView.Registry64);
        using var opened = root.OpenSubKey(key);
        return opened?.GetValue(name) switch
        {
            null => null,
            string text => text,
            _ => throw new InvalidDataException("The registry value is not a string.")
        };
    }
}
