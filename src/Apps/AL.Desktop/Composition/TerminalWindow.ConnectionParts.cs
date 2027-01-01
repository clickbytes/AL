namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private const string ConnectionsPage = "Connections";
    private ConnectionCatalogView? connectionsView;
    private ConnectionCatalog Catalog => parts.Commands.Catalog;
    private ConnectionProfile[] connectionProfiles => Catalog.Profiles;
    private ConnectionLauncher Connections => field ??= new(Catalog, paneState, Context.Navigation, Seen,
        statusBar.Activity, Notices, RefreshConnectionsAsync, LaunchSshProfileAsync,
        profile => { using var process = WindowsRdpLauncher.Start(profile); });
    private ConnectionCommands ConnectionEntries => field ??= new(Catalog, Connections, paneState,
        OpenConnectionsAsync, FailedSshCommands);

    private static bool IsConnectionCatalogFailure(Exception error) => ConnectionCatalog.IsReadFailure(error);
    private Task<bool> OpenConnectionsAsync() => tools.OpenAsync(ConnectionsPage);

    private async Task RefreshConnectionsAsync()
    {
        using var activity = connectionsView?.ReadingProfiles();
        await Catalog.RefreshAsync();
    }

    private Task ConnectProfileAsync(ConnectionProfile expected, WorkspaceAxis? split, Guid? screen, Guid? pane) =>
        Connections.ConnectAsync(expected, split, screen, pane);

    private ConnectionCatalogView BuildConnectionsView()
    {
        if (connectionsView is not null) Catalog.Changed -= connectionsView.SetProfiles;
        connectionsView = new ConnectionCatalogView(committedTheme,
            () =>
            {
                foreach (var window in PreferenceWindows()) _ = window.RefreshConnectionsAsync();
            },
            (profile, split, _, _) => ConnectProfileAsync(profile, split,
                split.HasValue ? displayedTab : null,
                split.HasValue ? ActiveLayout?.ActivePaneId : null));
        Catalog.Changed += connectionsView.SetProfiles;
        connectionsView.SetProfiles(connectionProfiles, null);
        return connectionsView;
    }
}
