/// <summary>
/// The data folders that Desktop keeps under the temporary folder for a test session instance. Remove them only after a
/// pass: a failed run keeps them.
/// </summary>
internal static class RunData
{
    private static readonly string[] Folders =
        ["AL-agent-tests", "AL-approval-tests", "AL-preferences-tests", "AL-workspace-tests"];

    /// <summary>Removes the folders of the current instance of this process.</summary>
    internal static void Remove() => Remove(Folders);

    /// <summary>Removes the saved sessions, layouts and projects of the current instance.</summary>
    internal static void RemoveWorkspaces() => Remove(["AL-workspace-tests"]);

    private static void Remove(string[] folders)
    {
        var instance = Guid.Parse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE")!).ToString("N");
        // Pooled connections hold the database files.
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var name in folders)
        {
            var folder = new DirectoryInfo(Path.Combine(Path.GetTempPath(), name, instance));
            if (folder.Exists) folder.Delete(recursive: true);
        }
    }
}
