using System.Reflection;
using AL.Desktop;
using AL.Session.Contracts;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;

internal static class HomeRuleChecks
{
    internal static void Run()
    {
        var window = new TerminalWindow(diagnostic: true) { Width = 900, Height = 580, ShowsHomeWithoutScreen = true };
        try
        {
            window.Show();
            VisualConsistencyChecks.Flush(window);
            Require(Shown(window, "HomeNewTerminal") is not null, "a window without a screen shows Home");
            Require(Shown(window, "HomeReturnToTerminal") is null, "without a screen there is nothing to go back to");
            SaysWhyNothingOpens(window);

            var terminal = new SessionInfo(Guid.NewGuid(), "pwsh", 12000, 1, 1, true, false);
            Inventory(window, [terminal], terminal);
            Require(Shown(window, "HomeNewTerminal") is null, "the first screen takes the place of Home");

            Inventory(window, [], null);
            Require(Shown(window, "HomeNewTerminal") is null, "a screen whose terminal is gone stays a screen");

            CloseOnlyScreen(window);
            Require(Shown(window, "HomeNewTerminal") is not null, "Home returns after the last screen");
            ReachesTerminalsInBackground(window, terminal);
            Console.WriteLine("PASS Home is shown exactly while the window has no screen");
        }
        finally { window.Close(); }
    }

    // This window has no host, so the shortcut of a new screen can do nothing.
    private static void SaysWhyNothingOpens(TerminalWindow window)
    {
        window.KeyPress(Key.T, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.T, "");
        window.KeyRelease(Key.T, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.T, "");
        VisualConsistencyChecks.Flush(window);
        Require(window.Notices.History.FirstOrDefault()?.Text == "Session host offline",
            "the shortcut of a new screen is dropped without a word");
    }

    private static void ReachesTerminalsInBackground(TerminalWindow window, SessionInfo terminal)
    {
        var tools = (WorkspaceToolHost)typeof(TerminalWindow)
            .GetField("tools", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
        Inventory(window, [terminal], null);
        Require(!Listed(), "Explorer opens by itself on Home");
        var asked = (Task)typeof(TerminalWindow).GetMethod("ShowBackgroundTerminalsAsync",
            BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null)!;
        VisualConsistencyChecks.Complete(window, asked, "the terminals in background");
        VisualConsistencyChecks.Flush(window);
        Require(Listed() && Shown(window, "HomeNewTerminal") is not null,
            "a window without a screen does not lead to its terminals in background");
        tools.Open("Sessions");
        VisualConsistencyChecks.Flush(window);
        Require(!Listed(), "Explorer stays over another page");
        Inventory(window, [], null);

        // The rows need a host; the preview probe opens one of them.
        bool Listed() => window.GetVisualDescendants().OfType<ListBox>().Any(list =>
            list.Name == "SessionOverviewList" && list.IsEffectivelyVisible);
    }

    private static void Inventory(TerminalWindow window, SessionInfo[] entries, SessionInfo? current)
    {
        typeof(SessionController).GetProperty("Sessions")!.SetValue(window.Controller, entries);
        if (current is not null) ConnectedFixture.ShowScreen(window, current, entries);
        window.RefreshInventory(entries, connected: true);
        typeof(TerminalWindow).GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);
        VisualConsistencyChecks.Flush(window);
    }

    private static void CloseOnlyScreen(TerminalWindow window)
    {
        var tabs = (WorkspaceTabs)typeof(TerminalWindow)
            .GetProperty("tabs", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
        var closed = window.CloseScreenAsync(tabs.Views.Single().ViewId);
        VisualConsistencyChecks.Complete(window, closed, "the screen to close");
        Require(closed.Result, "the screen closes");
        VisualConsistencyChecks.Flush(window);
    }

    private static Button? Shown(Window window, string name) => window.GetVisualDescendants().OfType<Button>()
        .SingleOrDefault(button => button.Name == name && button.IsEffectivelyVisible);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
