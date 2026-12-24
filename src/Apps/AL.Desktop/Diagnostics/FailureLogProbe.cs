using AL.FailureLog;
using Avalonia.Threading;

namespace AL.Desktop;

/// <summary>Causes a failure in the published application and reads its entry from the log.</summary>
internal static class FailureLogProbe
{
    private const string Message = "AL_PRIVATE_FAILURE_TEXT";

    internal static async Task RunAsync()
    {
        var folder = FailureLogLocation.Folder();
        UiFailureReporter.Ledger.Expect("UI dispatcher", typeof(InvalidOperationException));
        Dispatcher.UIThread.Post(() => throw new InvalidOperationException(Message));
        await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background);
        var entry = await File.ReadAllTextAsync(Path.Combine(folder, FailureLogLocation.Desktop));
        if (!entry.Contains("operation: UI dispatcher", StringComparison.Ordinal) ||
            !entry.Contains(typeof(InvalidOperationException).FullName!, StringComparison.Ordinal) ||
            entry.Contains(Message, StringComparison.Ordinal))
            throw new InvalidOperationException($"Unexpected failure log entry in {folder}");
        // Main gave this probe its own instance, so the folder holds nothing else.
        Directory.Delete(folder, recursive: true);
    }
}
