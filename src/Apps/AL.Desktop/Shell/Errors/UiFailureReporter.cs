using Avalonia.Controls;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using AL.FailureLog;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace AL.Desktop;

internal static class UiFailureReporter
{
    internal const string Status = "The action failed. Try again, or use Open log folder.";
    private static FailureLogFile? log;
    private static readonly ConditionalWeakTable<Exception, object?> unhandled = [];

    internal static FailureLedger Ledger { get; } = new();

    /// <summary>Only the application writes a file; a test that records a failure leaves the user's log alone.</summary>
    internal static void LogTo(FailureLogFile? file) => log = file;

    internal static void Record(Exception failure, string operation, string description = Status)
    {
        Ledger.Receive(operation, failure);
        // Written on the calling thread, so that the entry of a crash is on the disk before the process ends.
        log?.Write(operation, failure);
        try
        {
            // Exception messages can contain terminal input, clipboard text, or local paths.
            Trace.TraceError("{0}: {1}. {2}{3}{4}", operation, failure.GetType().FullName,
                description, Environment.NewLine, failure.StackTrace);
        }
        catch (Exception)
        {
            // A failing trace listener must not hide the original failure or enter the dispatcher again.
        }
    }

    /// <summary>
    /// For the global handlers. A cancellation that nobody caught is not a failure. Avalonia also faults the task of a
    /// posted job that threw, so the finalizer hands over the same exception a second time.
    /// </summary>
    internal static void ReportUnhandled(Exception failure, string operation)
    {
        IReadOnlyCollection<Exception> causes =
            failure is AggregateException group ? group.Flatten().InnerExceptions : [failure];
        if (causes.All(cause => cause is OperationCanceledException || unhandled.TryGetValue(cause, out _))) return;
        foreach (var cause in causes) unhandled.AddOrUpdate(cause, null);
        Report(failure, operation);
    }

    /// <summary>The verdict of a test run. Null when no failure was unexpected or missing.</summary>
    internal static string? Problems()
    {
        // A faulted task that nobody awaits is reported only when it is finalized.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        return Ledger.Problems();
    }

    internal static void Report(Exception failure, string operation)
    {
        Record(failure, operation);
        try
        {
            if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;
            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    Post(desktop.Windows);
                }
                catch (Exception statusFailure) { Record(statusFailure, "Status update"); }
            });
        }
        catch (Exception statusFailure) { Record(statusFailure, "Scheduling status update"); }
    }

    /// <summary>
    /// Says it in the active window, or in the window that owns the active dialog. With the person in another program
    /// no window is active, and the first open one says it.
    /// </summary>
    internal static void Post(IEnumerable<Window> windows)
    {
        var open = windows.ToArray();
        var window = open.FirstOrDefault(item => item.IsActive);
        while (window is not null and not INoticeWindow) window = window.Owner as Window;
        (window as INoticeWindow ?? open.OfType<INoticeWindow>()
                .FirstOrDefault(item => item is not TerminalWindow { IsShownInFrame: false }))
            ?.Notify(Status, NoticeSeverity.Failure, new("Open log folder", OpenLogFolderAsync));
    }

    internal static Task OpenLogFolderAsync() => UiCommand.RunAsync(() =>
    {
        FolderLauncher.Open(FailureLogLocation.Folder());
        return Task.CompletedTask;
    }, "Open log folder");
}
