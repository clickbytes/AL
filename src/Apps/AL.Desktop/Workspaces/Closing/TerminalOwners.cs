namespace AL.Desktop;

/// <summary>Ownership includes the hidden windows in the same frame and the window now closing.</summary>
internal sealed class TerminalOwners(IAgentWindow own, Guid workspace, Func<IEnumerable<IAgentWindow>> open)
{
    internal Func<Guid, bool>[] WithPanes() =>
        open().Where(window => !ReferenceEquals(window, own)).Append(own)
            .Select(window => (Func<Guid, bool>)window.Shows).ToArray();

    internal HashSet<Guid> OpenSessions() =>
        open().OfType<IWorkspaceWindow>().Where(window => !window.IsClosing)
            .Select(window => window.Workspace.Id).Append(workspace).ToHashSet();
}
