namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private ConnectionCatalogView? connectionsView;

    private ConnectionCatalogView BuildConnectionsView()
    {
        connectionsView = new ConnectionCatalogView(committedTheme,
            () =>
            {
                foreach (var window in PreferenceWindows()) _ = window.RefreshConnectionsAsync();
            },
            (profile, split, _, _) => ConnectProfileAsync(profile, split,
                split.HasValue ? displayedTab : null,
                split.HasValue ? ActiveLayout?.ActivePaneId : null));
        connectionsView.SetProfiles(connectionProfiles, null);
        return connectionsView;
    }
}
