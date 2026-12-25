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
        host.Register("Sessions", Page("Sessions"));
        host.Register("Resources", Page("Resources"), () =>
        {
            entered++;
            return Task.CompletedTask;
        });

        if (!await host.OpenAsync("Sessions") || host.Current != "Sessions")
            throw new InvalidOperationException("Workspace page did not open.");
        if (!await host.OpenAsync("Resources") || host.Current != "Resources" || entered != 1)
            throw new InvalidOperationException("Page entry did not run after a switch.");
        host.ReturnToTerminal();
        if (host.Current is not null)
            throw new InvalidOperationException("Returning to the terminal failed.");

        host.CanReturnToTerminal = () => false;
        await host.OpenAsync("Sessions");
        host.Leave();
        host.Close("Sessions");
        if (host.Current != "Sessions")
            throw new InvalidOperationException("A page without a terminal behind it must stay.");
    }

    private static ToolPage Page(string name) => new(name, "", Brushes.Black, Brushes.Gray);

    /// <summary>For a check whose window has no screen but stands for one that has a terminal to go back to.</summary>
    internal static void AllowReturn(TerminalWindow window)
    {
        var host = (WorkspaceToolHost)typeof(TerminalWindow)
            .GetField("tools", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
        host.CanReturnToTerminal = () => true;
        host.RefreshReturn();
    }
}
