using AL.Commands;

namespace AL.Desktop;

// One start command for each agent profile, published as a unit.
internal static class AgentCommandSource
{
    private const string Name = "agents";
    private const string ShellName = "agent-shells";

    internal static void Publish(ContributedCommands commands, IReadOnlyList<AgentCommandProfile> profiles,
        Func<bool> canStart, Func<AgentCommandProfile, Task<string>> start,
        Func<AgentCommandProfile, Task<string>>? shell = null)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(canStart);
        ArgumentNullException.ThrowIfNull(start);
        var contributions = AgentCommands.Contributions(profiles);
        var byId = profiles.DistinctBy(AgentCommands.Id).ToDictionary(AgentCommands.Id, StringComparer.Ordinal);
        commands.Publish(Name, contributions, new CommandSource(
            permission => permission == AgentCommands.StartPermission && canStart(),
            (command, _) => start(byId[command.Id])));
        if (shell is null) return;
        var shells = profiles.DistinctBy(ShellId).ToDictionary(ShellId, StringComparer.Ordinal);
        commands.Publish(ShellName, shells.Select(entry => new CommandContribution(entry.Key,
            $"New shell with {entry.Value.AdapterName}: {entry.Value.ProfileName}", CapabilityScope.Window,
            AgentCommands.StartPermission)).ToArray(), new CommandSource(
            permission => permission == AgentCommands.StartPermission && canStart(),
            (command, _) => shell(shells[command.Id])));
    }

    internal static string ShellId(AgentCommandProfile profile) => AgentCommands.Id(profile) + ".shell";
}
