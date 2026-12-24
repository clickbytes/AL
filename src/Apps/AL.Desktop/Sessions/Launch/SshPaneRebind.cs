namespace AL.Desktop;

// Binds a reconnected session to its pane in the layout of the moment. Another pane may have been
// activated while SSH connected, so only the removal of the pane ends the reconnect.
internal static class SshPaneRebind
{
    internal static WorkspaceLayout? Apply(WorkspaceLayout current, Guid pane, Guid session)
    {
        if (current.Panes.All(leaf => leaf.PaneId != pane)) return null;
        return WorkspaceLayout.TryRestore(Replace(current.Root, pane, session), current.ActivePaneId, out var next)
            ? next : null;
    }

    private static WorkspaceNode Replace(WorkspaceNode node, Guid pane, Guid session) => node switch
    {
        WorkspacePane leaf when leaf.PaneId == pane => leaf with { SessionId = session },
        WorkspaceSplit split => split with
        {
            First = Replace(split.First, pane, session),
            Second = Replace(split.Second, pane, session)
        },
        _ => node
    };
}
