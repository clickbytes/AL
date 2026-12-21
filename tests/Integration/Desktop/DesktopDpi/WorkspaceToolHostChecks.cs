using AL.Desktop;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

internal static class WorkspaceToolHostChecks
{
    internal static async Task RunAsync()
    {
        var host = new WorkspaceToolHost(Brushes.Transparent, Brushes.Black, Brushes.Gray,
            Brushes.Blue, Brushes.LightGray);
        var entered = 0;
        host.Register("First", new Border());
        host.Register("Second", new Border(), () =>
        {
            entered++;
            return Task.CompletedTask;
        });

        if (!await host.OpenAsync("First") || host.Current != "First")
            throw new InvalidOperationException("Workspace page did not open.");
        host.CanLeaveAsync = _ => Task.FromResult(false);
        if (await host.OpenAsync("Second") || host.Current != "First" || entered != 0)
            throw new InvalidOperationException("A refused page switch changed selection or entered the page.");

        var delayed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        host.CanLeaveAsync = _ => delayed.Task;
        var firstAttempt = host.OpenAsync("Second");
        if (await host.OpenAsync("Second"))
            throw new InvalidOperationException("A second navigation entered while a leave decision was pending.");
        delayed.SetResult(false);
        while (!firstAttempt.IsCompleted)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Yield();
        }
        if (firstAttempt.GetAwaiter().GetResult() || host.Current != "First" || entered != 0)
            throw new InvalidOperationException("A delayed refusal changed page state.");

        host.CanLeaveAsync = _ => Task.FromResult(true);
        if (!await host.OpenAsync("Second") || host.Current != "Second" || entered != 1)
            throw new InvalidOperationException("Page entry did not run after an accepted switch.");
        if (!await host.ReturnToTerminalAsync() || host.Current is not null)
            throw new InvalidOperationException("Returning to the terminal failed.");
    }
}
