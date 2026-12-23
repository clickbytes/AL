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
            var plain = Snapshot(pane);

            // Versions 1 to 5 carry no account. Version 1 is a bare window array.
            for (var version = WorkspaceSnapshot.LegacySchemaVersion; version <= WorkspaceSnapshot.ConnectionSchemaVersion; version++)
            {
                var saved = plain with { Info = plain.Info with { Id = Guid.NewGuid() } };
                store.Save(saved);
                Rewrite(path, saved.Info.Id, version, version == 1 ? "CAST(json_extract(payload,'$.windows') AS BLOB)" : "payload");
                var read = store.Load(saved.Info.Id);
                Check(read?.Info.SchemaVersion == version &&
                    read.Windows.Single().Tabs.Single().Root == pane, $"read version {version} without an account");
            }
            var connected = Snapshot(pane with { ConnectionProfileId = Guid.NewGuid(), ConnectionDestination = "dev@host.example" });
            store.Save(connected);
            Rewrite(path, connected.Info.Id, WorkspaceSnapshot.ConnectionSchemaVersion, "payload");
            Check(store.Load(connected.Info.Id)?.Windows.Single().Tabs.Single() == connected.Windows.Single().Tabs.Single(),
                "version 5 keeps its SSH mapping");

            var agent = Snapshot(pane with { AgentProfileId = account });
            store.Save(agent);
            Check(store.Load(agent.Info.Id) is { Info.SchemaVersion: 6 } current &&
                current.Windows.Single().Tabs.Single().Root == pane with { AgentProfileId = account }, "version 6 round trip");

            foreach (var invalid in new[]
            {
                pane with { AgentProfileId = Guid.Empty },
                pane with { AgentProfileId = account, ConnectionProfileId = Guid.NewGuid() }
            })
                try { store.Save(Snapshot(invalid)); throw new InvalidOperationException("Invalid agent pane accepted."); }
                catch (InvalidDataException) { }

            var mislabeled = agent with { Info = agent.Info with { Id = Guid.NewGuid() } };
            store.Save(mislabeled);
            Rewrite(path, mislabeled.Info.Id, WorkspaceSnapshot.ConnectionSchemaVersion, "payload");
            Check(store.Load(mislabeled.Info.Id) is null, "version 5 cannot carry an account");
            passed = true;
            Console.WriteLine("PASS agent accounts in layouts: versions 1 to 5 read, version 6 round trip and invalid values");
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

    private static void Rewrite(string path, Guid id, int version, string payload)
    {
        using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"UPDATE workspace_snapshots SET schema_version=$version,payload={payload} WHERE id=$id";
        command.Parameters.AddWithValue("$version", version);
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        Check(command.ExecuteNonQuery() == 1, "fixture row");
    }

    private static void Check(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
    }
}
