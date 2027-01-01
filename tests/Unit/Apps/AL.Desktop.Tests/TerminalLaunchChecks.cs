using AL.Desktop;

internal static class TerminalLaunchChecks
{
    internal static async Task RunAsync()
    {
        await using var host = new SessionController();
        var life = new StandInLife();
        var notices = new StandInNotices();
        var opener = new StandInOpener();
        var active = new StandInActivePane(host);
        var defaults = new LaunchDefaults();
        var settings = new SettingsPresenter(() => throw new InvalidOperationException("No settings read expected."));
        var launch = new TerminalLaunch(host, settings, defaults, life, active, opener, notices,
            () => throw new InvalidOperationException("An offline host cannot open a dialog."));
        await launch.ChooseAsync(() => false);
        Check(!launch.Discovering && opener.Starts.Count == 0, "disconnected without discovery");
        Check(launch.ShellChoiceName("cmd") == WorkspaceStyle.ProfileLabel("cmd"), "regular shell caption");
        var starter = launch.Shells;
        Check(ReferenceEquals(starter, launch.Shells), "the shell starter belongs to a single window");

        var phases = new WindowPhases();
        var identities = new PaneIdentities();
        var panes = new WindowPaneState();
        var profile = new ConnectionProfile(Guid.NewGuid(), "Test", ConnectionProtocol.Ssh, "localhost");
        var ssh = new SshProfileLaunch(host, phases, life, notices, opener, defaults, identities, panes);
        await ssh.LaunchAsync(profile, WorkspaceAxis.Horizontal, _ => throw new InvalidOperationException(), "");
        Check(notices.Texts is ["The SSH profile is unavailable or invalid."] && opener.Starts.Count == 0,
            "a disconnected launch cannot split the active pane");
        Check(!ssh.ReconnectCommands([profile], (_, _, _) => throw new InvalidOperationException()).Any(),
            "no reconnect command without a saved pane");
        life.Ending = true;
        await ssh.LaunchAsync(profile, null, _ => throw new InvalidOperationException(), "");
        Check(notices.Texts.Count == 1, "closing suppresses the warning");

        var placement = new SshPanePlacement(panes, identities, new StandInNavigator(), active, life, new StandInLayout());
        var first = Guid.NewGuid();
        var next = Guid.NewGuid();
        placement.Remember(first, profile);
        placement.Remember(next, profile, first);
        Check(identities.Connections.Count == 1 && identities.Connections[next] == profile,
            "the new binding replaces the old process only");
        var activity = new StandInActivity();
        var reconnect = new SshPaneReconnect(host, phases, life, panes, defaults, activity, notices, placement);
        life.Ending = false;
        await reconnect.ReconnectAsync(Guid.NewGuid(), Guid.NewGuid(), profile, new(
            (_, _, _) => throw new InvalidOperationException(), (_, _) => throw new InvalidOperationException(),
            (_, _) => throw new InvalidOperationException(), (_, _, _, _, _) => throw new InvalidOperationException(),
            (_, _, _, _, _) => throw new InvalidOperationException()));
        Check(activity.Begun.Count == 0 && !phases.IsChangingLayout, "a missing pane cannot trigger reconnection");
    }

    private static void Check(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Terminal launch: " + what);
    }
}
