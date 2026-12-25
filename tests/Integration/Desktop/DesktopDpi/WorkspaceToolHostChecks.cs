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
        if (!await host.OpenAsync("Second") || host.Current != "Second" || entered != 1)
            throw new InvalidOperationException("Page entry did not run after a switch.");
        if (!await host.ReturnToTerminalAsync() || host.Current is not null)
            throw new InvalidOperationException("Returning to the terminal failed.");
    }
}
