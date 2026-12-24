namespace AL.Desktop;

internal static class SshAttemptChecks
{
    internal static Task RunAsync()
    {
        var failed = new WorkspacePane(Guid.NewGuid(), Guid.NewGuid());
        var other = new WorkspacePane(Guid.NewGuid(), Guid.NewGuid());
        Check(WorkspaceLayout.TryRestore(failed, failed.PaneId, out var start), "fixture layout");
        Check(start!.TrySplit(failed.PaneId, other, Guid.NewGuid(), WorkspaceAxis.Horizontal, 50, out var split), "fixture split");
        Check(split!.TryActivate(other.PaneId, out var elsewhere), "fixture activation");
        var session = Guid.NewGuid();
        var bound = SshPaneRebind.Apply(elsewhere!, failed.PaneId, session);
        Check(bound is not null && bound.ActivePaneId == other.PaneId &&
            bound.Panes.Single(leaf => leaf.PaneId == failed.PaneId).SessionId == session &&
            bound.Panes.Single(leaf => leaf.PaneId == other.PaneId).SessionId == other.SessionId,
            "activating another pane abandoned or misbound the reconnect");
        Check(elsewhere!.TryClose(failed.PaneId, out var closed) &&
            SshPaneRebind.Apply(closed!, failed.PaneId, session) is null, "a removed pane still received the session");
        Console.WriteLine("PASS SSH reconnect binds its pane after another was activated and stops when it is gone");
        return Task.CompletedTask;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
