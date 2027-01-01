namespace AL.Desktop;

internal sealed class ConnectionLauncher(
    ConnectionCatalog catalog, IPanes panes, WindowNavigationState navigation, IWindowLife life,
    IActivity progress, INotices notices, Func<Task> refresh, Func<ConnectionProfile, WorkspaceAxis?, Task> ssh,
    Action<ConnectionProfile> rdp)
{
    private bool connectionLaunching;

    internal async Task ConnectAsync(ConnectionProfile expected, WorkspaceAxis? split, Guid? screen, Guid? pane)
    {
        if (life.Ending) return;
        if (connectionLaunching)
        {
            notices.Post("A connection is already opening.", NoticeSeverity.Information);
            return;
        }
        connectionLaunching = true;
        var revision = navigation.Revision;
        try
        {
            ConnectionProfile? profile;
            using (progress.Begin($"Checking profile · {expected.Name}"))
                profile = await catalog.FindAsync(expected.Id);
            if (life.Ending) return;
            if (profile is null || profile != expected)
            {
                notices.Post("This connection was changed or removed. Choose it again in Connections.", NoticeSeverity.Warning);
                await refresh();
                return;
            }
            if (profile.Protocol == ConnectionProtocol.Rdp)
            {
                using var activity = progress.Begin($"Opening Remote Desktop · {profile.Name}");
                rdp(profile);
                notices.Post($"Sent {profile.Name} to Remote Desktop.", NoticeSeverity.Success);
                return;
            }
            if (split.HasValue && (screen != panes.DisplayedScreen || pane is null ||
                pane != panes.ActiveLayout?.ActivePaneId || navigation.Revision != revision))
            {
                notices.Post("The target pane changed. Select the connection again.", NoticeSeverity.Warning);
                return;
            }
            using (progress.Begin($"Starting SSH client · {profile.Name}"))
                await ssh(profile, split);
        }
        catch (Exception failure) when (ConnectionCatalog.IsReadFailure(failure) || failure is System.ComponentModel.Win32Exception)
        {
            notices.Post($"Could not open connection: {failure.Message}", NoticeSeverity.Failure);
        }
        finally { connectionLaunching = false; }
    }
}
