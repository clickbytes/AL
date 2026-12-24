using AL.Session.Contracts;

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
        return CheckOwnershipAsync();
    }

    private static async Task CheckOwnershipAsync()
    {
        var created = new SessionInfo(Guid.NewGuid(), "ssh", 1, 1, 3, true, false);
        var closed = new List<(Guid, long)>();
        SessionInfo? held = created;
        SshSessionLease Lease() => new(() => held, (id, epoch) => { closed.Add((id, epoch)); return Task.CompletedTask; });

        Check(!await Lease().CloseAbandonedAsync() && closed.Count == 0, "a reconnect without a session closed one");
        var abandoned = Lease();
        abandoned.Created(created);
        Check(await abandoned.CloseAbandonedAsync() && closed.SequenceEqual([(created.Id, 3L)]),
            "an abandoned reconnect left its session on the host");
        var shown = Lease();
        shown.Created(created);
        shown.Shown();
        Check(!await shown.CloseAbandonedAsync() && closed.Count == 1, "a session that a pane shows was closed");
        var observer = Lease();
        observer.Created(created);
        held = created with { CanWrite = false };
        Check(!await observer.CloseAbandonedAsync() && closed.Count == 1, "a session held by another writer was closed");
        Console.WriteLine("PASS an abandoned SSH reconnect closes the session it created and no other");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
