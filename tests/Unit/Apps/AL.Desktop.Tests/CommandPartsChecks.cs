using AL.Desktop;
using AL.Workspaces;

internal static class CommandPartsChecks
{
    internal static async Task RunAsync()
    {
        OneUpdatePerOpenWindow();
        await using var host = new SessionController();
        var window = new StandInWindow(host);
        var (screen, pane) = window.Add(Guid.NewGuid());
        await DispatchAsync(window, pane);
        await CatalogAsync();
        await ConnectionAsync(window.Panes, screen, pane);
    }

    private static void OneUpdatePerOpenWindow()
    {
        var broadcast = new PreferenceBroadcast();
        int a = 0, b = 0;
        var first = new PreferenceFollower(broadcast, _ => a++);
        var second = new PreferenceFollower(broadcast, _ => b++);
        first.Follow();
        first.Follow();
        second.Follow();
        broadcast.Publish(DesktopPreferences.Default);
        Check(a == 1 && b == 1, "one update per open window");
        second.Stop();
        second.Stop();
        broadcast.Publish(DesktopPreferences.Default);
        Check(a == 2 && b == 1, "no updates after closing");
        second.Follow();
        broadcast.Publish(DesktopPreferences.Default);
        Check(a == 3 && b == 2, "one update on reopening");
    }

    private static async Task DispatchAsync(StandInWindow window, Guid pane)
    {
        var navigation = new WindowNavigationState();
        var modal = false;
        var scope = new CommandScope(new StandInActivePane(window.Host), window.Panes, navigation, () => modal,
            window.Phases, window.Host);
        var captured = scope.CapturePaletteTarget(pane);
        Check(captured() && scope.LaunchBlocker is not null, "an offline host still accepts local commands");
        var notices = new StandInNotices();
        int runs = 0;
        var action = new WorkspaceCommand("Run", "", () => { runs++; return Task.CompletedTask; }, Id: "run");
        var registry = new CommandRegistry([new DelegatedCommands("example", _ =>
            [action, (action with { Id = "disabled" }).Blocked("Refusal")])],
            new DelegatedCommands("developer", _ => []), () => scope.Available, command => command);
        // Neither stand-in source reads the context.
        var dispatcher = new CommandDispatcher(registry, () => null!, scope, notices);
        modal = true;
        Check(!captured() && !await dispatcher.TryRunAsync("run", null), "a dialog owns input");
        modal = false;
        Check(await dispatcher.TryRunAsync("disabled", null) && runs == 0 &&
            notices.Texts.Single().Contains("Refusal"), "disabled commands explain why");
        Check(!await dispatcher.TryRunAsync("unknown", null) && await dispatcher.TryRunAsync("run", null) &&
            runs == 1, "only the requested command runs");
        navigation.ViewChanged();
        Check(!captured() && scope.CapturePaletteTarget(pane)(), "returning to the same pane cannot revive a target");
    }

    private static async Task CatalogAsync()
    {
        var life = new StandInLife();
        var previous = new TaskCompletionSource<ConnectionProfile[]>();
        var next = previous;
        var catalog = new ConnectionCatalog(life, () => next.Task);
        var saved = new ConnectionProfile(Guid.NewGuid(), "One", ConnectionProtocol.Ssh, "one.example");
        var changes = new List<string?>();
        catalog.Changed += (_, error) => changes.Add(error);
        var older = catalog.RefreshAsync();
        next = new();
        next.SetResult([saved]);
        await catalog.RefreshAsync();
        previous.SetException(new IOException("old read"));
        await older;
        Check(changes is [null] && catalog.Profiles.Single() == saved, "an old failure cannot erase a new read");
        next = new();
        next.SetException(new IOException("new read"));
        await catalog.RefreshAsync();
        Check(changes is [null, "new read"] && catalog.Profiles.Length == 0, "a failed read clears stale commands");
        next = new();
        var last = catalog.RefreshAsync();
        life.Ending = true;
        next.SetResult([saved]);
        await last;
        Check(changes.Count == 2 && catalog.Profiles.Length == 0, "nothing is posted after closing");
    }

    private static async Task ConnectionAsync(IPanes panes, Guid screen, Guid pane)
    {
        var life = new StandInLife();
        var navigation = new WindowNavigationState();
        var progress = new StandInActivity();
        var notices = new StandInNotices();
        var ssh = new ConnectionProfile(Guid.NewGuid(), "One", ConnectionProtocol.Ssh, "one.example");
        var rdp = new ConnectionProfile(Guid.NewGuid(), "Two", ConnectionProtocol.Rdp, "two.example");
        var pending = new TaskCompletionSource<ConnectionProfile[]>();
        var catalog = new ConnectionCatalog(life, () => pending.Task);
        var remote = new List<ConnectionProfile>();
        var splits = new List<WorkspaceAxis?>();
        var launch = new ConnectionLauncher(catalog, panes, navigation, life, progress, notices,
            catalog.RefreshAsync, (_, split) => { splits.Add(split); return Task.CompletedTask; }, remote.Add);
        Task Split() => launch.ConnectAsync(ssh, WorkspaceAxis.Horizontal, screen, pane);
        var request = Split();
        await Split();
        Check(progress.Running == 1 && notices.LastSeverity == NoticeSeverity.Information, "single pending connection");
        navigation.ViewChanged();
        pending.SetResult([ssh, rdp]);
        await request;
        Check(progress.Running == 0 && splits.Count == 0 && notices.LastSeverity == NoticeSeverity.Warning,
            "a stale split is refused even when the user has returned to the same pane");
        await launch.ConnectAsync(ssh with { Host = "changed.example" }, null, null, null);
        Check(splits.Count == 0 && catalog.Profiles.Length == 2, "a changed profile triggers a fresh read");
        var source = new ConnectionCommands(catalog, launch, panes, () => Task.FromResult(true), () => []);
        var entries = source.Entries(new(true, false, false, false)).ToArray();
        Check(entries.Select(entry => entry.Id).SequenceEqual(["connections.open", "connection.ssh.open",
            "connection.ssh.split-right", "connection.ssh.split-down", "connection.rdp.open"]),
            "only SSH profiles offer splits");
        await entries[2].Execute();
        await entries[4].Execute();
        Check(splits is [WorkspaceAxis.Horizontal] && remote.Single() == rdp && progress.Running == 0,
            "the chosen profiles reach separate launchers");
        pending = new();
        request = Split();
        life.Ending = true;
        pending.SetResult([ssh]);
        await request;
        Check(progress.Running == 0 && splits.Count == 1, "a closed window never launches after a read");
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException("Command parts: " + message);
    }
}
