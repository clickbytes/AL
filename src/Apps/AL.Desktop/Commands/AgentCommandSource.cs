using AL.Commands;

namespace AL.Desktop;

// One start command for each agent profile, published as a unit.
internal static class AgentCommandSource
{
    private const string Name = "agents";

    internal static void Publish(ContributedCommands commands, IReadOnlyList<AgentCommandProfile> profiles,
        Func<bool> canStart, Func<AgentCommandProfile, Task<string>> start)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(canStart);
        ArgumentNullException.ThrowIfNull(start);
        var contributions = AgentCommands.Contributions(profiles);
        var byId = profiles.DistinctBy(AgentCommands.Id).ToDictionary(AgentCommands.Id, StringComparer.Ordinal);
        commands.Publish(Name, contributions, new CommandSource(
            permission => permission == AgentCommands.StartPermission && canStart(),
            (command, _) => start(byId[command.Id])));
    }
}
