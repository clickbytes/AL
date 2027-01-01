namespace AL.Desktop;

internal sealed class ConnectionCommands(ConnectionCatalog catalog, ConnectionLauncher launch, IPanes panes,
    Func<Task<bool>> open, Func<IEnumerable<WorkspaceCommand>> failedSsh)
{
    internal IEnumerable<WorkspaceCommand> Entries(CommandAvailability state)
    {
        yield return new("Connections", "", open, "browse ssh rdp remote hosts", Id: "connections.open");
        foreach (var command in failedSsh()) yield return command.Blocked(state.Screen);
        var screen = panes.DisplayedScreen;
        var pane = panes.ActiveLayout?.ActivePaneId;
        foreach (var profile in catalog.Profiles)
        {
            var rdp = profile.Protocol == ConnectionProtocol.Rdp;
            yield return Entry(rdp ? "Open in Remote Desktop" : "Connect in new screen",
                rdp ? "connection.rdp.open" : "connection.ssh.open", null);
            if (!rdp)
            {
                yield return Entry("Connect in split right", "connection.ssh.split-right", WorkspaceAxis.Horizontal);
                yield return Entry("Connect in split down", "connection.ssh.split-down", WorkspaceAxis.Vertical);
            }

            WorkspaceCommand Entry(string title, string id, WorkspaceAxis? split) =>
                new(title, "", () => launch.ConnectAsync(profile, split, screen, pane),
                    $"{profile.Protocol} {profile.Name} {profile.Host}",
                    split.HasValue ? PaletteCategory.Pane : PaletteCategory.App, profile.Name,
                    split.HasValue ? state.Screen : null, id, profile.Id, PerObject: true);
        }
    }
}
