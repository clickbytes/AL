namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private const string ConnectionsPage = "Connections";
    private ConnectionProfile[] connectionProfiles = [];
    private int connectionRefresh;
    private bool connectionLaunching;

    private Task<bool> OpenConnectionsAsync() => tools.OpenAsync(ConnectionsPage);

    private async Task RefreshConnectionsAsync()
    {
        var revision = ++connectionRefresh;
        using var activity = connectionsView?.ReadingProfiles();
        try
        {
            var profiles = await Task.Run(() => ConnectionProfileStore.Open().List().ToArray());
            if (closing || revision != connectionRefresh) return;
            connectionProfiles = profiles;
            connectionsView?.SetProfiles(profiles, null);
        }
        catch (Exception failure) when (IsConnectionCatalogFailure(failure))
        {
            if (closing || revision != connectionRefresh) return;
            connectionProfiles = [];
            connectionsView?.SetProfiles([], failure.Message);
        }
    }

    private static bool IsConnectionCatalogFailure(Exception error) => error is IOException or
        InvalidDataException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or
        System.Text.Json.JsonException or NotSupportedException;

    private IEnumerable<WorkspaceCommand> ConnectionCommands(CommandAvailability state)
    {
        yield return new("Connections", "", OpenConnectionsAsync, "browse ssh rdp remote hosts", Id: "connections.open");
        foreach (var command in FailedSshCommands()) yield return command.Blocked(state.Screen);
        var screen = displayedTab;
        var pane = ActiveLayout?.ActivePaneId;
        foreach (var profile in connectionProfiles)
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
                new(title, "", () => ConnectProfileAsync(profile, split, screen, pane),
                    $"{profile.Protocol} {profile.Name} {profile.Host}",
                    split.HasValue ? PaletteCategory.Pane : PaletteCategory.App, profile.Name,
                    split.HasValue ? state.Screen : null, id, profile.Id, PerObject: true);
        }
    }

    private async Task ConnectProfileAsync(ConnectionProfile expected, WorkspaceAxis? split, Guid? screen, Guid? pane)
    {
        if (closing) return;
        if (connectionLaunching)
        {
            Notify("A connection is already opening.", NoticeSeverity.Information);
            return;
        }
        connectionLaunching = true;
        try
        {
            using var activity = statusBar.Activity.Begin($"Checking profile · {expected.Name}");
            var profile = await Task.Run(() => ConnectionProfileStore.Open().List().FirstOrDefault(p => p.Id == expected.Id));
            if (closing) return;
            if (profile is null || profile != expected)
            {
                Notify("This connection was changed or removed. Choose it again in Connections.", NoticeSeverity.Warning);
                await RefreshConnectionsAsync();
                return;
            }
            if (profile.Protocol == ConnectionProtocol.Rdp)
            {
                activity.Message = $"Opening Remote Desktop · {profile.Name}";
                using var process = WindowsRdpLauncher.Start(profile);
                Notify($"Sent {profile.Name} to Remote Desktop.", NoticeSeverity.Success);
                return;
            }
            if (split.HasValue && (screen != displayedTab || pane is null || pane != ActiveLayout?.ActivePaneId))
            {
                Notify("The target pane changed. Select the connection again.", NoticeSeverity.Warning);
                return;
            }
            activity.Message = $"Starting SSH client · {profile.Name}";
            await LaunchSshProfileAsync(profile, split);
        }
        catch (Exception failure) when (IsConnectionCatalogFailure(failure) || failure is System.ComponentModel.Win32Exception)
        {
            Notify($"Could not open connection: {failure.Message}", NoticeSeverity.Failure);
        }
        finally { connectionLaunching = false; }
    }
}
