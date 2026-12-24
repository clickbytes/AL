using AL.Workspaces;
using Microsoft.Data.Sqlite;

internal static class WorkspaceAgentProfileChecks
{
    internal static void Run()
    {
        var directory = Directory.CreateTempSubdirectory("al-agent-layout-");
        var passed = false;
        try
        {
            var path = Path.Combine(directory.FullName, "workspaces.db");
            var store = new WorkspaceSnapshotStore(path);
            var account = Guid.NewGuid();
            var pane = new WorkspacePaneSnapshot(Guid.NewGuid(), "generic", Session: new(Guid.NewGuid(), Guid.NewGuid()));

            var agent = Snapshot(pane with { AgentProfileId = account });
            store.Save(agent);
            Check(store.Load(agent.Info.Id) is { } current &&
                current.Windows.Single().Tabs.Single().Root == pane with { AgentProfileId = account }, "account round trip");

            foreach (var invalid in new[]
            {
                pane with { AgentProfileId = Guid.Empty },
                pane with { AgentProfileId = account, ConnectionProfileId = Guid.NewGuid() }
            })
                try { store.Save(Snapshot(invalid)); throw new InvalidOperationException("Invalid agent pane accepted."); }
                catch (InvalidDataException) { }

            passed = true;
            Console.WriteLine("PASS agent accounts in layouts: round trip and invalid values");
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (passed) directory.Delete(recursive: true);
            else Console.WriteLine($"Test data kept in {directory.FullName}");
        }
    }

    private static WorkspaceSnapshot Snapshot(WorkspacePaneSnapshot pane)
    {
        var tab = new WorkspaceTabSnapshot(Guid.NewGuid(), pane.Id, pane);
        return new WorkspaceSnapshot(new(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, null,
            WorkspaceSnapshotKind.Automatic, WorkspaceSnapshot.CurrentSchemaVersion),
            [new WorkspaceWindowSnapshot(Guid.NewGuid(), WorkspaceWindowMode.Normal, "Carbon", tab.Id, [tab])]);
    }

    private static void Check(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
    }
}
