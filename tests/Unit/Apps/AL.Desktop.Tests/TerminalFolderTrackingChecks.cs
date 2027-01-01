using AL.Desktop;
using AL.Workspaces;

internal static class TerminalFolderTrackingChecks
{
    internal static async Task RunAsync()
    {
        await UpdatesVisibleTerminalsAsync();
        await WritesInOrderAsync();
    }

    private static async Task UpdatesVisibleTerminalsAsync()
    {
        await using var host = new SessionController();
        var life = new StandInLife();
        var phases = new WindowPhases();
        var visible = false;
        using var tracking = new TerminalFolderTracking(host, new WindowPaneState(), life, phases, () => visible,
            new((_, _) => throw new InvalidOperationException("The host has no writer.")));
        var refreshed = 0;
        void Tick() => tracking.Tick(() => refreshed++);
        Tick();
        visible = true;
        Tick();
        visible = false;
        using (phases.Enter(WindowPhase.RestoringLayout, reason => throw new InvalidOperationException(reason)))
            Tick();
        Tick();
        life.Ending = true;
        Tick();
        tracking.Stop();
        await tracking.QueueAsync();
        Check(refreshed == 2, "only an active workspace with no page refreshes its footers");
    }

    private static async Task WritesInOrderAsync()
    {
        var link = new WorkspaceSessionLink(Guid.NewGuid(), Guid.NewGuid());
        var changed = new WorkspaceSessionLink(Guid.NewGuid(), link.SessionId);
        var calls = new List<string>();
        var writes = new TerminalFolderWrites((_, path) =>
        {
            calls.Add(path);
            if (calls.Count == 1) throw new IOException("transient storage failure");
            return calls.Count > 2;
        });
        Task Queue(WorkspaceSessionLink target, string path) =>
            writes.QueueAsync(new Dictionary<WorkspaceSessionLink, string> { [target] = path });
        var pending = new[] { Queue(link, "one"), Queue(link, "one"), Queue(link, "one"), Queue(link, "one"),
            Queue(link, "two"), Queue(changed, "two") };
        await writes.QueueAsync(new Dictionary<WorkspaceSessionLink, string>());
        Check(writes.Idle && pending.All(task => task.IsCompletedSuccessfully), "an empty final flush waits for prior writes");
        Check(calls.SequenceEqual(["one", "one", "one", "two", "two"]),
            "retry failures, skip saved folders and distinguish a new host generation");
    }

    private static void Check(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Folder tracking: " + what);
    }
}
