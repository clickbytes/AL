using AL.Desktop;
using AL.FailureLog;

internal static class FailureLogChecks
{
    private const string Message = "private terminal text";

    internal static async Task RunAsync()
    {
        var folder = Directory.CreateTempSubdirectory("al-failure-log-checks-");
        try
        {
            await VerifyEntriesAsync(Path.Combine(folder.FullName, "logs", "desktop.log"));
            VerifyUnwritableFolder(folder.FullName);
            VerifyFolderToOpen(Path.Combine(folder.FullName, "open", "new folder"));
        }
        catch
        {
            Console.Error.WriteLine($"Failure log checks kept {folder.FullName}");
            throw;
        }
        finally { UiFailureReporter.LogTo(null); }
        folder.Delete(recursive: true);
    }

    private static async Task VerifyEntriesAsync(string path)
    {
        UiFailureReporter.LogTo(new FailureLogFile(path, "check"));
        await UiCommand.RunAsync(static () => throw new InvalidOperationException(Message), "Command of the interface");
        await UiCommand.RunAsync(static () => throw new OperationCanceledException(), "Cancelled command");
        UiFailureReporter.ReportUnhandled(new AggregateException(new IOException(Message)), "Background task");
        var posted = new InvalidDataException(Message);
        UiFailureReporter.ReportUnhandled(posted, "UI dispatcher");
        UiFailureReporter.ReportUnhandled(new AggregateException(posted), "Second report of a job");
        UiFailureReporter.ReportUnhandled(new AggregateException(new TaskCanceledException()), "Cancelled task");
        UiFailureReporter.ReportUnhandled(new TaskCanceledException(), "Cancelled job");
        UiFailureReporter.Record(new ApplicationException(Message), "Unhandled exception");
        var log = File.ReadAllText(path);
        foreach (var operation in new[] { "Command of the interface", "Background task", "UI dispatcher", "Unhandled exception" })
            Check(log.Split($"operation: {operation}\n").Length == 2, $"One entry for: {operation}");
        Check(!log.Contains("Second report", StringComparison.Ordinal), "A posted job leaves one entry.");
        Check(!log.Contains("Cancelled", StringComparison.Ordinal), "A cancellation leaves no entry.");
        Check(!log.Contains(Message, StringComparison.Ordinal), "An entry holds no message.");
    }

    private static void VerifyUnwritableFolder(string folder)
    {
        var file = Path.Combine(folder, "a-file");
        File.WriteAllText(file, "");
        UiFailureReporter.LogTo(new FailureLogFile(Path.Combine(file, "desktop.log"), "check"));
        UiFailureReporter.Record(new InvalidOperationException(), "Unwritable folder");
    }

    private static void VerifyFolderToOpen(string folder)
    {
        var start = FolderLauncher.Prepare(folder);
        Check(Directory.Exists(folder) && start.FileName == "explorer.exe" && start.ArgumentList is [var only] &&
            only == folder, "The folder is created and passed to Explorer as one argument.");
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
