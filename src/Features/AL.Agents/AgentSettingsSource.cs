namespace AL.Agents;

/// <summary>Who a settings source applies to, which also decides what its path is relative to.</summary>
public enum AgentSettingsScope
{
    /// <summary>The configuration directory of the account.</summary>
    Account,
    /// <summary>Set for the computer: <see cref="AgentMachineSettings"/>.</summary>
    Managed,
    /// <summary>The working folder of the agent.</summary>
    Project
}

public enum AgentRegistryHive { LocalMachine, CurrentUser }

public abstract record AgentSettingsPlace;

public sealed record AgentSettingsFile(string Path) : AgentSettingsPlace;

/// <summary>Every file of one extension in a folder. A name that starts with a dot is skipped.</summary>
public sealed record AgentSettingsFolder(string Path, string Extension) : AgentSettingsPlace;

/// <summary>A registry value that holds the text of a settings file.</summary>
public sealed record AgentSettingsRegistryValue(AgentRegistryHive Hive, string Key, string Name) : AgentSettingsPlace;

/// <summary>One place with settings that can make a CLI use something else than the stored login.</summary>
/// <param name="Place">Never a credential file.</param>
/// <param name="Names">The settings that are reported. Nothing else of the text leaves the reader.</param>
/// <param name="Find">
/// Returns which settings the text sets, or null when the text cannot be interpreted.
/// </param>
public sealed record AgentSettingsSource(AgentSettingsScope Scope, AgentSettingsPlace Place,
    IReadOnlyList<string> Names, Func<string, IReadOnlyList<string>?> Find)
{
    /// <summary>The CLI uses this source only when no earlier source of the same scope exists.</summary>
    public bool OnlyWithoutOthers { get; init; }
}
