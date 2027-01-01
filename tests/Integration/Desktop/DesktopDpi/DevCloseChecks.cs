using System.Diagnostics;
using System.Reflection;
using AL.Desktop;
using Avalonia.Threading;

internal static class DevCloseChecks
{
    internal static void Run()
    {
        var first = new TerminalWindow(diagnostic: true);
        var second = new TerminalWindow(diagnostic: true);
        try
        {
            first.Show();
            second.Show();
            Dispatcher.UIThread.RunJobs();
            var toggle = ShowHud(first);
            var other = ShowHud(second);
            var firstHost = AlDialogHost.For(first);
            var secondHost = AlDialogHost.For(second);

            Wait(first.CloseForRestoreRollbackAsync());
            Require(!firstHost.Children.OfType<ChaosHud>().Any(), "Closing left a frame HUD attached.");
            Wait(toggle.Execute());
            Require(!firstHost.Children.OfType<ChaosHud>().Any(), "A stale palette entry reopened a closed HUD.");
            Require(secondHost.Children.OfType<ChaosHud>().Count() == 1, "The other window lost its frame HUD.");
            Wait(other.Execute());
            Require(!secondHost.Children.OfType<ChaosHud>().Any(), "The other window stopped accepting its own commands.");
        }
        finally
        {
            if (first.IsVisible) Wait(first.CloseForRestoreRollbackAsync());
            if (second.IsVisible) Wait(second.CloseForRestoreRollbackAsync());
        }
    }

    private static WorkspaceCommand ShowHud(TerminalWindow window)
    {
        var commands = typeof(TerminalWindow).GetMethod("DevCommands", BindingFlags.Instance | BindingFlags.NonPublic)!;
        IEnumerable<WorkspaceCommand> Read() => (IEnumerable<WorkspaceCommand>)commands.Invoke(window, null)!;
        if (Read().SingleOrDefault(command => command.Id == "dev.enable") is { } enable) Wait(enable.Execute());
        var toggle = Read().Single(command => command.Id == "dev.chaos.hud");
        Wait(toggle.Execute());
        Require(AlDialogHost.For(window).Children.OfType<ChaosHud>().Count() == 1, "The HUD did not start.");
        return toggle;
    }

    private static void Wait(Task task)
    {
        var timer = Stopwatch.StartNew();
        while (!task.IsCompleted && timer.Elapsed < CheckLimits.Hang)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(1);
        }
        if (!task.IsCompleted) throw new TimeoutException("The developer command did not finish.");
        task.GetAwaiter().GetResult();
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
