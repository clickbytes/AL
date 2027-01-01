using AL.Desktop;
using AL.Session.Contracts;

internal static class ScreenOpenerChecks
{
    internal static void Run() => PaneHost.InUiContext(() =>
    {
        using var shared = new PaneHost();
        using var window = new PaneWindow(shared);
        var opener = window.Window.Context.Opener;
        var panes = window.Window.Context.Panes;
        var host = window.Window.Controller;

        // A custom shell can wait for review and return null when the user cancels.
        var review = new TaskCompletionSource<SessionInfo?>(TaskCreationOptions.RunContinuationsAsynchronously);
        SessionController? creator = null;
        var installed = 0;
        var refused = 0;
        var pending = opener.OpenAsync(new PaneStart((owner, _) =>
        {
            creator = owner;
            return review.Task;
        }, PaneStart.NoScreen), _ => installed++, _ => refused++);
        window.Until(() => creator is not null, "The shell was not offered for review.");
        var duplicate = opener.OpenShellAsync("cmd", null);
        window.Do(duplicate);
        Check(duplicate.Result is null && opener.Blocker is not null, "a second command was accepted during review");
        review.SetResult(null);
        window.Do(pending);
        window.Do(host.RefreshListAsync());
        Check(pending.Result is null && installed == 0 && refused == 1 && creator is { Connected: false } &&
            shared.StartedSize is null && host.Sessions.Count == 0 && window.Screens == 0 &&
            panes.Layouts.Count == 0 && panes.Views.Count == 0 && opener.Blocker is null,
            "a cancelled start left a screen, pane, connection, terminal or opening permit");

        var grid = opener.StartingGrid;
        var opening = opener.OpenShellAsync("cmd", null);
        window.Do(opening);
        Check(opening.Result is { } terminal && window.Shows(terminal.Id) && window.Writes(terminal.Id) &&
            shared.StartedSize == grid && host.Sessions.Count == 1 && window.Screens == 1 &&
            panes.Layouts.Count == 1 && panes.Views.Count == 1, "one action must open and select exactly one screen");

        // A pane that reaches the wrong generation cannot take the terminal away from its original host.
        var existing = shared.Terminals.Add(true);
        using var other = new PaneHost();
        var connections = new List<SessionController>();
        window.Window.PaneConnecting = controller =>
        {
            connections.Add(controller);
            (connections.Count == 1 ? shared : other).Host.Serve(controller);
        };
        var changed = opener.OpenAsync(PaneStart.Existing(existing), _ => installed++);
        window.Do(changed);
        Check(changed.Result is null && installed == 0 && connections.Count == 2 &&
            connections.All(connection => !connection.Connected) && shared.Terminals.Running(existing.Id) &&
            window.Screens == 1 && panes.Layouts.Count == 1 && panes.Views.Count == 1 && opener.Blocker is null,
            "the tentative pane must be disposed without ending an existing terminal");
    });

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException("Screen opening: " + message);
    }
}
