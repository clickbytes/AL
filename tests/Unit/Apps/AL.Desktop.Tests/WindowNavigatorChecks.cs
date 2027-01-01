using AL.Desktop;

internal static class WindowNavigatorChecks
{
    internal static async Task RunAsync()
    {
        await using var host = new SessionController();
        var window = new StandInWindow(host);
        var life = new StandInLife();
        var session = Guid.NewGuid();
        var observer = window.Add(session);
        var writer = window.Add(session);
        var steps = window.Steps;
        var navigator = new WindowNavigator(life, window.Panes, steps.LeavePage, steps.ShowTerminalAsync,
            id => window.State.DisplayedScreen = id, steps.ActivatePane, steps.FocusPane, steps.OpenPageAsync,
            steps.RestoreFocus, steps.BringForward);
        Guid[] screens = [observer.Screen, writer.Screen];
        var local = navigator.LocalPane(screens, session, id => id == writer.Pane);
        Check(local == writer, "writer before observer");
        var title = HandoffPicker.LocalTitle(local, (screen, pane) => (screen, pane) == writer ? "Writer" : "Observer", "cmd");
        Check(title == "Writer · cmd", "Send to names the writable pane even when its viewer is listed first");
        Check(navigator.LocalPane(screens, session, _ => false) == observer, "stable order when only viewing");
        Check(navigator.LocalPane(screens, Guid.NewGuid(), _ => true) is null, "unmounted session");
        await navigator.ShowScreenAsync(writer.Screen);
        navigator.FocusPane(writer.Pane);
        Check(window.Panes.DisplayedScreen == writer.Screen &&
            steps.Steps.SequenceEqual(["leave page", $"focus {writer.Pane}"]), "leave tool before focus");
        life.Ending = true;
        await navigator.ShowScreenAsync(observer.Screen);
        navigator.FocusPane(observer.Pane);
        Check(steps.Steps.Count == 2 && window.Panes.DisplayedScreen == writer.Screen, "closing blocks focus changes");
        CheckLayoutChanges(window.Phases);
    }

    private static void CheckLayoutChanges(WindowPhases phases)
    {
        int labels = 0, overviews = 0, writes = 0;
        var ready = false;
        var changes = new LayoutChanges(phases, () => labels++, () => overviews++, () => ready, () => writes++);
        changes.Changed();
        Check((labels, overviews, writes) == (1, 1, 0), "empty layout");
        ready = true;
        using (phases.Enter(WindowPhase.RestoringLayout, Fail)) changes.Changed();
        Check((labels, overviews, writes) == (2, 1, 0), "hide incomplete restore");
        changes.Changed();
        Check((labels, overviews, writes) == (3, 2, 1), "save completed restore");
        using var close = phases.Enter(WindowPhase.Closing, Fail);
        close!.Commit();
        changes.Changed();
        Check((labels, overviews, writes) == (4, 2, 1), "leave the last good layout on disk");
    }

    private static void Fail(string stage) => throw new InvalidOperationException(stage);
    private static void Check(bool success, string stage)
    {
        if (!success) Fail(stage);
    }
}
