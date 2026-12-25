using System.Reflection;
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
        host.ReturnToTerminal();
        if (host.Current is not null)
            throw new InvalidOperationException("Returning to the terminal failed.");

        host.CanReturnToTerminal = () => false;
        await host.OpenAsync("First");
        host.Leave();
        host.Close("First");
        if (host.Current != "First")
            throw new InvalidOperationException("A page without a terminal behind it must stay.");
    }

    /// <summary>For a check whose window has no screen but stands for one that has a terminal to go back to.</summary>
    internal static void AllowReturn(TerminalWindow window)
    {
        var host = (WorkspaceToolHost)typeof(TerminalWindow)
            .GetField("tools", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
        host.CanReturnToTerminal = () => true;
        host.RefreshReturn();
    }
}
