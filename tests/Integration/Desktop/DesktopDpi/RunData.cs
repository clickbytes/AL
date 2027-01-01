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

    /// <summary>The folders of the current instance that exist.</summary>
    internal static IEnumerable<string> Existing() => Of(Folders).Where(Directory.Exists).ToArray();

    private static void Remove(string[] folders)
    {
        var waited = System.Diagnostics.Stopwatch.StartNew();
        foreach (var folder in Of(folders).Where(Directory.Exists))
        {
            while (true)
            {
                // Pooled connections hold the database files, and so does a window that still saves as it closed.
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try
                {
                    Directory.Delete(folder, recursive: true);
                    break;
                }
                catch (Exception failure) when (failure is IOException or UnauthorizedAccessException &&
                    waited.Elapsed < CheckLimits.Hang)
                {
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    Thread.Sleep(100);
                }
            }
        }
    }

    private static IEnumerable<string> Of(string[] folders)
    {
        var instance = Guid.Parse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE")!).ToString("N");
        return folders.Select(name => Path.Combine(Path.GetTempPath(), name, instance));
    }
}
