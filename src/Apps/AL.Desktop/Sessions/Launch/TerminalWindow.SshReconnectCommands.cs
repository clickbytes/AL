namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    internal IEnumerable<WorkspaceCommand> FailedSshCommands()
    {
        if (displayedTab is not Guid tab || ActiveLayout is not { } layout) yield break;
        foreach (var leaf in layout.Panes.Where(leaf => leaf.SessionId is null))
        {
            var id = leaf.PaneId;
            if (panes.GetValueOrDefault(id) is not { } view ||
                restoredPaneBindings.GetValueOrDefault(id) is not { ConnectionProfileId: { } profile } saved) continue;
            var name = connectionProfiles.FirstOrDefault(item => item.Id == profile)?.Name ??
                saved.ConnectionDestination ?? "saved profile";
            yield return new($"Reconnect SSH · {name}", "", () => ReconnectSavedSshAsync(tab, id, view),
                $"ssh reconnect {saved.ConnectionDestination}", PaletteCategory.Session,
                Id: "ssh.reconnect", TargetId: id);
        }
    }
}
