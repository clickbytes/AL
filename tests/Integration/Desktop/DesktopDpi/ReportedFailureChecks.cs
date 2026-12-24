using System.Reflection;
using System.Runtime.CompilerServices;
using AL.Desktop;
using Avalonia.Threading;

/// <summary>
/// The headless application handles every exception of the interface, so the run fails here when one was reported
/// that no check declared.
/// </summary>
internal static class ReportedFailureChecks
{
    private const string Message = "private terminal text";

    internal static void Run()
    {
        VerifyLedger();
        VerifyGlobalHandlers();
        VerifyOpenLogFolderCommand();
    }

    /// <summary>Call after the last check.</summary>
    internal static void Verify()
    {
        Dispatcher.UIThread.RunJobs();
        if (UiFailureReporter.Problems() is { } problems) throw new InvalidOperationException(problems);
        Console.WriteLine($"PASS {UiFailureReporter.Ledger.Received} reported failures, all declared");
    }

    private static void VerifyLedger()
    {
        var ledger = new FailureLedger();
        Check(ledger.Problems() is null, "An empty ledger passes.");
        ledger.Expect("Timer", typeof(IOException));
        Check(ledger.Problems()?.Contains("Missing expected failure: Timer: System.IO.IOException") == true,
            "A declared failure that does not arrive fails.");
        ledger.Receive("Timer", new IOException(Message));
        Check(ledger.Problems() is null, "A declared failure passes.");
        ledger.Receive("Timer", new IOException(Message));
        var problems = ledger.Problems() ?? "";
        Check(problems.Contains("Timer: System.IO.IOException") && !problems.Contains(Message),
            "A second failure of one declaration fails, and is named without its message.");
        var other = new FailureLedger();
        other.Expect("Timer", typeof(IOException));
        try { throw new InvalidOperationException(Message); }
        catch (Exception failure) { other.Receive("Timer", failure); }
        problems = other.Problems() ?? "";
        Check(problems.Contains("Timer: System.InvalidOperationException") && problems.Contains(nameof(VerifyLedger)) &&
            problems.Contains("Missing expected failure"), "Another type is unexpected and is named with its stack.");
    }

    private static void VerifyGlobalHandlers()
    {
        var before = UiFailureReporter.Ledger.Received;
        UiFailureReporter.Ledger.Expect("UI dispatcher", typeof(InvalidOperationException));
        Dispatcher.UIThread.Post(static () => throw new InvalidOperationException(Message));
        Dispatcher.UIThread.Post(static () => throw new OperationCanceledException());
        Dispatcher.UIThread.RunJobs();
        UiFailureReporter.Ledger.Expect("Background task", typeof(AggregateException));
        AbandonFailedTask();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        Check(UiFailureReporter.Ledger.Received == before + 2,
            "A posted job and a background task each report one failure, the job not twice, and a cancellation none.");
    }

    // A frame of its own, so that nothing keeps the task alive.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AbandonFailedTask() => _ = Task.FromException(new InvalidOperationException(Message));

    private static void VerifyOpenLogFolderCommand()
    {
        const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
        var window = new TerminalWindow(diagnostic: true);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var commands = (IEnumerable<WorkspaceCommand>)typeof(TerminalWindow).GetMethod("Commands", members)!
            .Invoke(window, null)!;
        Check(commands.Count(command => command.Title == "Open log folder") == 1,
            "The command palette offers the log folder.");
        window.Close();
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
