using AL.Desktop;
using AL.Workspaces;
using Avalonia.Threading;
using Microsoft.Data.Sqlite;

/// <summary>A workspace database of another format is refused with a message and left as it is.</summary>
internal static class SavedDataFormatChecks
{
    internal static void Run()
    {
        var previous = Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE");
        var instance = Guid.NewGuid();
        Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", instance.ToString("D"));
        var context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "AL-workspace-tests", instance.ToString("N")));
        var database = Path.Combine(folder.FullName, "workspaces.db");
        var window = new TerminalWindow(diagnostic: true);
        var passed = false;
        try
        {
            // The store also loads the SQLite library.
            new WorkspaceCatalogStore(database).Create("Saved");
            using (var db = new SqliteConnection($"Data Source={database};Pooling=False"))
            {
                db.Open();
                using var command = db.CreateCommand();
                command.CommandText = "PRAGMA user_version = 2;";
                command.ExecuteNonQuery();
            }
            var before = File.ReadAllBytes(database);
            window.Show();
            var resume = window.ResumeLastAsync();
            var deadline = DateTime.UtcNow + CheckLimits.Hang;
            while (!resume.IsCompleted)
            {
                if (DateTime.UtcNow > deadline) throw new TimeoutException("Startup did not finish.");
                Dispatcher.UIThread.RunJobs();
                Thread.Yield();
            }
            resume.GetAwaiter().GetResult();
            var said = string.Join(" | ", window.Notices.History.Select(notice => notice.Text));
            if (!window.IsVisible || !said.Contains("another format (version 2)", StringComparison.Ordinal))
                throw new InvalidOperationException($"Startup must say why it did not resume: {said}");
            if (!File.ReadAllBytes(database).SequenceEqual(before))
                throw new InvalidOperationException("The refused database changed.");
            passed = true;
        }
        finally
        {
            window.Close();
            SynchronizationContext.SetSynchronizationContext(context);
            Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", previous);
            if (passed) folder.Delete(recursive: true);
            else Console.WriteLine($"Saved data check files kept: {folder.FullName}");
        }
        Console.WriteLine("PASS a database of another format is named at startup and stays unchanged");
    }
}
