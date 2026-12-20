using System.Diagnostics;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace AL.Desktop;

internal static class UiFailureReporter
{
    internal const string Status = "The action failed. Try again.";

    internal static void Record(Exception failure, string operation, string description = Status)
    {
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
