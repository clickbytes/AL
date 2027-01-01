using AL.Workspaces;
using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>Capture the window's current screens with their stable identities and optional dock.</summary>
internal sealed class SnapshotCapture(WindowSnapshotMap ids, WorkspaceTabs tabs, IPanes panes, ScreenNames names,
    ScreenLayoutState screens, PaneSnapshotSource bindings, Func<WorkspaceDockSnapshot?> dock)
{
    internal WorkspaceWindowSnapshot? Capture(bool canCapture, WindowState state, string? theme,
        string? marker, bool emptied)
    {
        // A dropped connection is not an authoritative empty inventory. Keep the prior layout intact.
        if (!canCapture) throw new InvalidOperationException("Reconnect the session host before saving this layout.");
        var saved = ids.Capture(tabs, panes.Layouts, names.Given, screens.Root, panes.DisplayedScreen, state, theme,
            bindings.Capture, marker, emptied);
        return saved is null ? null : saved with { Dock = dock() };
    }
}

/// <summary>Read the live pane's profile and keep saved bindings while its terminal is unavailable.</summary>
internal sealed class PaneSnapshotSource(IPanes panes, SessionController controller, PaneIdentities identities,
    AgentSessionProfiles profiles)
{
    internal PaneSnapshotBinding Capture(WorkspacePane pane)
    {
        var source = panes.Views.GetValueOrDefault(pane.PaneId);
        var attached = source?.Controller.Current;
        var session = attached ?? controller.Sessions.FirstOrDefault(item => item.Id == pane.SessionId);
        var saved = identities.Saved.GetValueOrDefault(pane.PaneId);
        var profile = session?.Shell ?? saved?.ProfileId ?? "generic";
        var generation = session is { Exited: false } && session.Id == pane.SessionId
            ? attached is null ? controller.Generation : source!.Controller.Generation : Guid.Empty;
        var font = source?.FontSizeOverride;
        var ssh = session is { } live ? identities.Connections.GetValueOrDefault(live.Id) : null;
        var connectionId = ssh?.Id ?? saved?.ConnectionProfileId;
        var destination = ssh is null || saved?.ConnectionProfileId == ssh.Id && saved.ConnectionDestination is not null
            ? saved?.ConnectionDestination : SshDestinationLabel.For(ssh);
        return new PaneSnapshotBinding(WindowRestorePlanner.NormalizeProfile(profile), saved?.WorkingDirectoryId,
            font, generation == Guid.Empty ? null : generation, saved?.Session, identities.Names.GetValueOrDefault(pane.PaneId),
            connectionId, destination,
            connectionId is null ? PaneAgentProfile.For(pane.SessionId, profiles, saved) : null);
    }
}
