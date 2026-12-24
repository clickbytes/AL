using AL.Commands;

namespace AL.Desktop;

// The start commands of each agent profile, published as a unit.
internal static class AgentCommandSource
{
    private const string Name = "agents";
    private const string ShellName = "agent-shells";
    private const string SplitName = "agent-splits-";

    internal static void Publish(ContributedCommands commands, IReadOnlyList<AgentCommandProfile> profiles,
        Func<bool> canStart, Func<AgentCommandProfile, Task<CommandOutcome>> start,
        Func<AgentCommandProfile, Task<CommandOutcome>>? shell = null,
        Func<AgentCommandProfile, WorkspaceAxis, Task<CommandOutcome>>? split = null)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(canStart);
        ArgumentNullException.ThrowIfNull(start);
        var contributions = AgentCommands.Contributions(profiles);
        var byId = profiles.DistinctBy(AgentCommands.Id).ToDictionary(AgentCommands.Id, StringComparer.Ordinal);
        commands.Publish(Name, contributions, new CommandSource(
            permission => permission == AgentCommands.StartPermission && canStart(),
            (command, _) => start(byId[command.Id])));
        if (shell is not null)
            PublishAll(ShellName, ShellId, "New shell", CapabilityScope.Window, shell);
        if (split is null) return;
        foreach (var axis in Enum.GetValues<WorkspaceAxis>())
            PublishAll(SplitName + axis, profile => SplitId(profile, axis), AgentSplitMenu.Direction(axis),
                CapabilityScope.View, profile => split(profile, axis));

        void PublishAll(string source, Func<AgentCommandProfile, string> id, string verb, CapabilityScope scope,
            Func<AgentCommandProfile, Task<CommandOutcome>> run)
        {
            var offered = profiles.DistinctBy(id).ToDictionary(id, StringComparer.Ordinal);
            commands.Publish(source, offered.Select(entry => new CommandContribution(entry.Key,
                $"{verb} with {entry.Value.AdapterName}: {entry.Value.ProfileName}", scope,
                AgentCommands.StartPermission)).ToArray(), new CommandSource(
                permission => permission == AgentCommands.StartPermission && canStart(),
                (command, _) => run(offered[command.Id])));
        }
    }

    internal static string ShellId(AgentCommandProfile profile) => AgentCommands.Id(profile) + ".shell";

    internal static string SplitId(AgentCommandProfile profile, WorkspaceAxis axis) =>
        AgentCommands.Id(profile) + (axis == WorkspaceAxis.Horizontal ? ".split.right" : ".split.down");
}
