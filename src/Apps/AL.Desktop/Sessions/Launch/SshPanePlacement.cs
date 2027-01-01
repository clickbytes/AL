using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>Operations supplied by the pane and recovery components of the current window.</summary>
internal sealed record SshPaneActions(SessionReport Report, Func<WorkspacePane, Guid, Pane> Create,
    Action<WorkspacePane, Pane> Configure, Action<Guid, Guid, WorkspaceLayout, Pane, Pane> Replace,
    Action<Guid, Guid, SessionInfo, Guid, SessionEnd> ShowEnd);

/// <summary>Keeps the selected pane and profile consistent when a reconnection replaces a terminal.</summary>
internal sealed class SshPanePlacement(IPanes panes, PaneIdentities identities, INavigator navigator, IActivePane active,
    IWindowLife life, ILayoutSaver saver)
{
    internal void Remember(Guid session, ConnectionProfile profile, Guid? previous = null)
    {
        if (previous is { } old) identities.Connections.Remove(old);
        identities.Connections[session] = profile;
    }

    internal async Task FollowAsync(Guid screen, Guid pane, WorkspaceLayout next, WorkspaceLayout before, Pane installed)
    {
        saver.Changed();
        if (panes.DisplayedScreen != screen) return;
        // Keep the pane that the user moved to while SSH connected.
        var follow = next.ActivePaneId == pane || next.ActivePaneId == before.ActivePaneId;
        if (follow) navigator.ActivatePane(pane);
        await installed.Controller.ClaimIfFreeAsync();
        if (!follow) return;
        if (!life.Ending) navigator.LeavePage();
        active.Terminal.Focus();
    }
}
