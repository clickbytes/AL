namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private const string ConnectionsPage = "Connections";
    private ConnectionProfile[] connectionProfiles = [];
    private readonly Dictionary<Guid, ConnectionProfile> sshProfiles = [];
    private int connectionRefresh;
    private bool connectionLaunching;

    private Task OpenConnectionsAsync()
    {
        tools.Open(ConnectionsPage);
        return Task.CompletedTask;
    }

    private async Task RefreshConnectionsAsync()
    {
        var revision = ++connectionRefresh;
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

    private IEnumerable<WorkspaceCommand> ConnectionCommands()
    {
        yield return new("Browse connections", "", OpenConnectionsAsync, "ssh rdp remote hosts", Id: "connections.open");
        foreach (var command in FailedSshCommands()) yield return command;
        var screen = displayedTab;
        var pane = ActiveLayout?.ActivePaneId;
        foreach (var profile in connectionProfiles)
        {
            var rdp = profile.Protocol == ConnectionProtocol.Rdp;
            yield return Entry(rdp ? "Open in Remote Desktop" : "Connect in new screen",
                rdp ? "connection.rdp.open" : "connection.ssh.open", null);
            if (!rdp && pane.HasValue)
            {
                yield return Entry("Connect in split right", "connection.ssh.split-right", WorkspaceAxis.Horizontal);
                yield return Entry("Connect in split down", "connection.ssh.split-down", WorkspaceAxis.Vertical);
            }

            WorkspaceCommand Entry(string title, string id, WorkspaceAxis? split) =>
                new(title, "", () => ConnectProfileAsync(profile, split, screen, pane),
                    $"{profile.Protocol} {profile.Name} {profile.Host}", split.HasValue ? PaletteCategory.Pane : PaletteCategory.App,
                    profile.Name, Id: id, TargetId: profile.Id);
        }
    }

    private async Task ConnectProfileAsync(ConnectionProfile expected, WorkspaceAxis? split, Guid? screen, Guid? pane)
    {
        if (connectionLaunching || closing) return;
        connectionLaunching = true;
        try
        {
            var profile = await Task.Run(() => ConnectionProfileStore.Open().List().FirstOrDefault(p => p.Id == expected.Id));
            if (closing) return;
            if (profile is null || profile != expected)
            {
                controller.SetMessage("This connection was changed or removed. Choose it again in Connections.");
                await RefreshConnectionsAsync();
                return;
            }
            if (profile.Protocol == ConnectionProtocol.Rdp)
            {
                using var process = WindowsRdpLauncher.Start(profile);
                controller.SetMessage("Remote Desktop opened.");
                return;
            }
            if (split.HasValue && (screen != displayedTab || pane is null || pane != ActiveLayout?.ActivePaneId))
            {
                controller.SetMessage("The target pane changed. Select the connection again.");
                return;
            }
            await LaunchSshProfileAsync(profile, split);
        }
        catch (Exception failure) when (IsConnectionCatalogFailure(failure) || failure is System.ComponentModel.Win32Exception)
        {
            controller.SetMessage($"Could not open connection: {failure.Message}");
        }
        finally { connectionLaunching = false; }
    }
}
