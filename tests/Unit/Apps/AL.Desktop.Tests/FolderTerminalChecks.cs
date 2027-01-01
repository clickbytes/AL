using AL.Desktop;
using AL.Session.Contracts;

internal static class FolderTerminalChecks
{
    internal static async Task RunAsync()
    {
        await using var host = new SessionController();
        var active = new StandInActivePane(host);
        var opener = new StandInOpener();
        var notices = new StandInNotices();
        var activity = new StandInActivity();
        var folder = AppContext.BaseDirectory;
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var shell = new FolderTerminals(active, opener, notices, activity, (_, _, _) => answer.Task,
            () => false, () => "cmd", () => null, "No split");

        var pending = shell.OpenShellHereAsync(folder);
        active.Current = false;
        answer.SetResult(true);
        await pending;
        Check(opener.Shells.Count == 0 && notices.Texts.Single() == CommandAvailability.Outdated,
            "a confirmation from a different pane cannot start a terminal");

        active.Current = true;
        await shell.OpenShellHereAsync(folder);
        Check(opener.Shells.Single() == (null, folder), "open the selected folder with the default shell");

        opener.Opens = new SessionInfo(Guid.NewGuid(), "cmd", 123, 1, 1, true, false);
        await shell.OpenFolderSplitAsync(folder, folder);
        Check(opener.Shells.Count == 2 && opener.Shells.Last() == ("cmd", folder) &&
            notices.Texts.Last().Contains("screen changed", StringComparison.Ordinal) && activity.Running == 0,
            "a changed first screen stops the right terminal and ends the activity");

        opener.Blocker = "Offline";
        await shell.OpenShellHereAsync(folder);
        Check(opener.Shells.Count == 2 && notices.Texts.Last() == "Offline", "offline shell cannot start");
    }

    private static void Check(bool success, string stage)
    {
        if (!success) throw new InvalidOperationException(stage);
    }
}
