namespace AL.Commands;

public sealed record AgentCommandProfile(Guid ProfileId, string AdapterId, string AdapterName, string ProfileName);

public static class AgentCommands
{
    public const string StartPermission = "agent.session.start";

    // The ID follows the profile, not its name: renaming changes only the title.
    public static string Id(AgentCommandProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return $"agent.{profile.AdapterId}.p{profile.ProfileId:N}";
    }

    public static IReadOnlyList<CommandContribution> Contributions(IEnumerable<AgentCommandProfile> profiles)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        return profiles.Select(profile => new CommandContribution(Id(profile),
            $"Start {profile.AdapterName}: {profile.ProfileName}", CapabilityScope.Window, StartPermission)).ToArray();
    }
}
