using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>A split captured before a new SSH pane starts.</summary>
internal sealed record SshSplit(string? Domain, Func<PaneStart, Action<Pane>, Task<Pane?>> InstallAsync);

internal sealed class SshProfileLaunch(SessionController host, WindowPhases phases, IWindowLife life,
    INotices notices, IScreenOpener opener, LaunchDefaults defaults, PaneIdentities identities, IPanes panes)
{
    internal async Task LaunchAsync(ConnectionProfile profile, WorkspaceAxis? split,
        Func<WorkspaceAxis, SshSplit?> capture, string noRoom)
    {
        if (life.Ending || profile.Protocol != ConnectionProtocol.Ssh || !profile.IsValid() ||
            !host.Connected || host.Busy || phases.IsRearranging || phases.IsOpeningScreen)
        {
            if (!life.Ending) notices.Refuse("The SSH profile is unavailable or invalid.");
            return;
        }

        void Remember(Pane pane)
        {
            if (pane.Controller.Current is { } attached) identities.Connections[attached.Id] = profile;
        }

        var destination = new SshDestination(profile.Host, profile.User, profile.Port);
        if (split is { } axis)
        {
            if (capture(axis) is not { } target)
            {
                notices.Refuse(noRoom);
                return;
            }
            await target.InstallAsync(PaneStart.Ssh(destination, target.Domain), Remember);
            return;
        }
        await opener.OpenAsync(PaneStart.Ssh(destination, defaults.Domain, opener.StartingGrid), Remember);
    }

    internal IEnumerable<WorkspaceCommand> ReconnectCommands(IReadOnlyList<ConnectionProfile> profiles,
        Func<Guid, Guid, Pane, Task> reconnect)
    {
        if (panes.DisplayedScreen is not Guid tab || panes.ActiveLayout is not { } layout) yield break;
        foreach (var leaf in layout.Panes.Where(leaf => leaf.SessionId is null))
        {
            var id = leaf.PaneId;
            if (panes.Views.GetValueOrDefault(id) is not { } view ||
                identities.Saved.GetValueOrDefault(id) is not { ConnectionProfileId: { } profile } saved) continue;
            var name = profiles.FirstOrDefault(item => item.Id == profile)?.Name ??
                saved.ConnectionDestination ?? "saved profile";
            yield return new($"Reconnect SSH · {name}", "", () => reconnect(tab, id, view),
                $"ssh reconnect {saved.ConnectionDestination}", PaletteCategory.Session,
                Id: "ssh.reconnect", TargetId: id);
        }
    }
}
