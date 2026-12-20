using AL.Desktop;
using AL.Workspaces;
using System.Data.Common;

internal static class WindowSnapshotWriterChecks
{
    internal static async Task RunAsync()
    {
        var instance = Guid.NewGuid();
        var previousInstance = Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE");
        var root = Path.Combine(Path.GetTempPath(), "AL-workspace-tests", instance.ToString("N"));
        Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", instance.ToString("D"));
        try
        {
            var goodId = Guid.NewGuid();
            var good = new Member(new WorkspaceContext(goodId, () => []));
            await new WindowSnapshotWriter(good, () => Task.CompletedTask).FlushAsync(true, true);
            Check(WorkspaceStartup.Resolve(true) == new WorkspaceStartup(WorkspaceStartupAction.Resume, goodId),
                "durable snapshot is remembered and resumes");

            var emptyId = Guid.NewGuid();
            var empty = new Member(new WorkspaceContext(emptyId, () => [])) { Empty = true };
            await new WindowSnapshotWriter(empty, () => Task.CompletedTask).FlushAsync(true, true);
            Check(LastWorkspaceMarker.Read(WorkspaceStorage.LastWorkspacePath())?.WorkspaceId == goodId,
                "empty workspace does not replace marker");
            Check(WorkspaceStartup.Resolve(true) == new WorkspaceStartup(WorkspaceStartupAction.Resume, goodId),
                "reopen chooses last good workspace after empty close");

            var database = Path.Combine(root, "workspaces.db");
            var parked = database + ".test-backup";
            File.Move(database, parked);
            Directory.CreateDirectory(database);
            try
            {
                var failedId = Guid.NewGuid();
                var failed = new Member(new WorkspaceContext(failedId, () => []));
                try
                {
                    await new WindowSnapshotWriter(failed, () => Task.CompletedTask).FlushAsync(true, true);
                    throw new Exception("Injected snapshot write failure was not observed.");
                }
                catch (Exception failure) when (failure is DbException or IOException or UnauthorizedAccessException)
                {
                }
            }
            finally
            {
                Directory.Delete(database, recursive: true);
                File.Move(parked, database);
            }
            Check(LastWorkspaceMarker.Read(WorkspaceStorage.LastWorkspacePath())?.WorkspaceId == goodId,
                "snapshot write failure preserves marker");
            Check(WorkspaceStartup.Resolve(true) == new WorkspaceStartup(WorkspaceStartupAction.Resume, goodId),
                "reopen chooses last good workspace after failed write");
            Console.WriteLine("PASS durable workspace marker survives empty close and injected snapshot I/O failure");
        }
        finally
        {
            Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", previousInstance);
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private sealed class Member(WorkspaceContext workspace) : IWorkspaceWindow
    {
        public WorkspaceContext Workspace => workspace;
        public bool IsChangingLayout => false;
        public bool IsClosing => false;
        public bool Empty { get; init; }
        public WorkspaceWindowSnapshot? CaptureWindow()
        {
            if (Empty) return null;
            var pane = new WorkspacePaneSnapshot(Guid.NewGuid(), "cmd");
            var tab = new WorkspaceTabSnapshot(Guid.NewGuid(), pane.Id, pane);
            return new(Guid.NewGuid(), WorkspaceWindowMode.Normal, "Carbon", tab.Id, [tab]);
        }
    }
}
