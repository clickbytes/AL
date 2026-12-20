namespace AL.Desktop;

internal static class UiCommand
{
    internal static async Task RunAsync(Func<Task> action, string operation)
    {
        try { await action(); }
        catch (OperationCanceledException) { }
        catch (Exception failure) { UiFailureReporter.Report(failure, operation); }
    }
}
