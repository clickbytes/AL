using AL.Desktop;
using AL.Session.Contracts;

internal static class AgentLaunchScreenChecks
{
    internal static async Task RunAsync()
    {
        await using var host = new SessionController();
        var navigator = new StandInNavigator();
        var opener = new StandInOpener();
        var defaults = new LaunchDefaults { Domain = "first", Shell = "cmd" };
        var profiles = new AgentSessionProfiles();
        var screens = new AgentLaunchScreens(opener, navigator, profiles, defaults);
        var notices = new StandInNotices();
        var life = new StandInLife();
        var pane = new StandInActivePane(host);
        var account = Guid.NewGuid();
        var session = new SessionInfo(Guid.NewGuid(), "cmd", 11, 12, 1, true, false);
        var progress = new List<string>();
        var start = new AgentStartWindow(host, pane, life, notices, Guid.NewGuid(), screens, progress: progress.Add);
        defaults.Domain = "next";
        Check(start.Domain == "first", "a pending start keeps the chosen group");
        Check(screens.DefaultShell(["cmd"]) == "cmd", "uses the offered default shell");
        Check(!start.Current && await start.KnownFolderAsync() is null, "disconnected without a folder");
        Check(await start.StartShellAsync(account, "cmd", null) is null && opener.Starts.Count == 0 &&
            progress.Count == 0 && navigator.Steps is ["leave page"], "a stale shell start opens nothing");
        Check(!screens.Prepare(() => true, () => true, start.Say) &&
            notices.Texts is ["Wait for the current host operation to finish."] &&
            notices.LastSeverity == NoticeSeverity.Warning, "busy host explains the refusal");
        Check(screens.Prepare(() => true, () => false, start.Say), "ready host accepts the request");

        Task<SessionInfo?> Create(SessionController owner, (int, int) grid)
        {
            Check(owner == host && grid == opener.StartingGrid, "the destination controls the initial grid");
            return Task.FromResult<SessionInfo?>(session);
        }

        var split = new AgentStartWindow(host, pane, life, notices, Guid.NewGuid(), screens,
            (id, create) => id == account ? create(host, opener.StartingGrid) : throw new InvalidOperationException(),
            progress.Add);
        Check(await split.LaunchAsync(account, Create) == session && opener.Starts.Count == 0 &&
            progress is ["Starting agent process…"], "custom placement bypasses the screen opener");
        await screens.AgentAsync(account, Create);
        Check(await opener.Starts.Single().Create(host, () => true) == session &&
            profiles.LastKnown(session.Id) == account, "a new screen remembers the launched account");
    }

    private static void Check(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Agent launch: " + what);
    }
}
