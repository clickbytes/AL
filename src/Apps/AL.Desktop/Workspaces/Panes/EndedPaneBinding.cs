using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

/// <summary>What a pane keeps of the terminal that ended in it, in every window.</summary>
internal static class EndedPaneBinding
{
    /// <summary>What the bar calls the terminal: the name of its pane, else what the terminal is.</summary>
    internal static string Name(string? paneName, SessionInfo session, AgentPaneTitle titles) =>
        paneName ?? titles.For(session.Id, session.Shell);

    /// <param name="ssh">The connection that the terminal used, when this window knows it.</param>
    internal static WorkspacePaneSnapshot Keep(Guid pane, SessionInfo session, Guid generation,
        WorkspacePaneSnapshot? saved, int? fontSize, string? name, ConnectionProfile? ssh, AgentSessionProfiles profiles)
    {
        var connection = session.Shell == "ssh" ? ssh?.Id ?? saved?.ConnectionProfileId : null;
        var destination = connection is null ? null
            : ssh is null || saved?.ConnectionProfileId == ssh.Id && saved.ConnectionDestination is not null
                ? saved?.ConnectionDestination : SshDestinationLabel.For(ssh);
        return new(pane, WindowRestorePlanner.NormalizeProfile(session.Shell), saved?.WorkingDirectoryId, fontSize,
            generation == Guid.Empty ? saved?.Session : new WorkspaceSessionLink(generation, session.Id), name,
            connection, destination,
            connection is null ? PaneAgentProfile.For(session.Id, profiles, saved) : null);
    }
}

internal static class SshDestinationLabel
{
    internal static string For(ConnectionProfile profile)
    {
        var host = profile.Host.Contains(':') && !(profile.Host.StartsWith('[') && profile.Host.EndsWith(']'))
            ? $"[{profile.Host}]" : profile.Host;
        return $"{(profile.User is null ? "" : profile.User + "@")}{host}{(profile.Port is null ? "" : ":" + profile.Port.Value.ToString(System.Globalization.CultureInfo.InvariantCulture))}";
    }
}
