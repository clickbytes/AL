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

    /// <summary>Only the application writes a file; a test that records a failure leaves the user's log alone.</summary>
    internal static void LogTo(FailureLogFile? file) => log = file;

    internal static void Record(Exception failure, string operation, string description = Status)
    {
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
                    if (desktop.Windows.OfType<TerminalWindow>().FirstOrDefault(window => window.IsActive) is { } active)
                        active.ReportUiFailure();
                }
                catch (Exception statusFailure) { Record(statusFailure, "Status update"); }
            });
        }
        catch (Exception statusFailure) { Record(statusFailure, "Scheduling status update"); }
    }
}
