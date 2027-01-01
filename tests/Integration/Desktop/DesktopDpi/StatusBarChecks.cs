using System.Reflection;
using AL.Desktop;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

internal static class StatusBarChecks
{
    const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal static void Run()
    {
        var shown = new SessionInfo(Guid.NewGuid(), "pwsh", 13001, 1, 1, true, false);
        var unshown = new SessionInfo(Guid.NewGuid(), "cmd", 13002, 1, 1, false, false);
        var window = new TerminalWindow(diagnostic: true) { Width = 900, Height = 580 };
        var other = new TerminalWindow(diagnostic: true) { Width = 900, Height = 580 };
        try
        {
            window.Show();
            other.Show();
            Refresh(window);
            var destination = Named<TextBlock>(window, "WorkspaceInputTarget");
            var message = Named<TextBlock>(window, "WorkspaceStatusMessage");
            Check(Visible(window, "HostOffline") && Visible(window, "ReconnectHost") && destination.Text == "No terminal",
                "Without the host the bar says so and offers Reconnect.");

            Attach(window, shown, unshown);
            Refresh(window);
            Check(!Visible(window, "HostOffline") && !Visible(window, "ReconnectHost"),
                "A connected window shows no offline state.");
            Check(!destination.IsVisible, "With keys in a terminal the bar shows no destination text.");
            var count = Named<Button>(window, "BackgroundTerminals");
            Check(count.IsEffectivelyVisible && Equals(count.Content, "1 in background"),
                $"A terminal without a pane is counted: {count.Content}");

            window.Notify("Could not save the layout.", NoticeSeverity.Failure);
            window.Notify("Layout restored.", NoticeSeverity.Success);
            Check(window.Notices.Unseen == 1 && Equals(Named<Button>(window, "NoticeHistory").Content, "Notices · 1"),
                "a result behind a pinned failure remains discoverable");
            Refresh(window);
            typeof(TerminalWindow).GetMethod("RefreshOutput", Members)!.Invoke(window, null);
            window.Terminal.Focus();
            VisualConsistencyChecks.Flush(window);
            Check(message.IsEffectivelyVisible && message.Text == "Could not save the layout." &&
                AutomationProperties.GetLiveSetting(message) == AutomationLiveSetting.Assertive &&
                Visible(window, "DismissNotice") && !Visible(window, "NoticeAction"),
                "Refresh, output, focus and later results leave a failure in the bar.");
            window.Notify(new string('w', 400), NoticeSeverity.Failure);
            VisualConsistencyChecks.Flush(window);
            var close = Named<Button>(window, "DismissNotice");
            Check(message.Bounds.Width > 0 && close.TranslatePoint(default, window)!.Value.X + close.Bounds.Width <=
                count.TranslatePoint(default, window)!.Value.X, "A long notice is trimmed and keeps its button.");
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "status-failure");
            Check(other.Notices.History.Count == 0 && !Visible(other, "DismissNotice"),
                "A second window of the session has its own list.");

            Click(window, "DismissNotice");
            Check(!message.IsEffectivelyVisible && window.Notices.History.Count == 3,
                "Dismissing keeps the history.");
            var ran = 0;
            window.Notify("Nothing was started.", NoticeSeverity.Warning, new("Try again", () =>
            {
                ran++;
                return Task.CompletedTask;
            }));
            VisualConsistencyChecks.Flush(window);
            Check(AutomationProperties.GetLiveSetting(message) == AutomationLiveSetting.Polite &&
                !Visible(window, "DismissNotice"), "A warning is polite and has no dismiss button.");
            Click(window, "NoticeAction");
            Check(ran == 1, "The action of a notice runs.");
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "status-warning");
            var activity = Named<StatusBarView>(window, "WorkspaceStatusBar").Activity;
            using var primary = activity.Begin("Opening terminal…");
            using var secondary = activity.Begin("Reading ports…");
            DispatcherPump.Until(() => activity.Summary is { } running && running.Contains("Opening terminal…") &&
                running.Contains("Reading ports…"), "The status bar did not show both tasks.");
            Click(window, "NoticeHistory");
            Check(window.Notices.Unseen == 0, "opening history acknowledges covered results");
            var working = Named<TextBlock>(window, "NoticeActivity");
            Check(working.Text?.Contains("Opening terminal…") == true && working.Text.Contains("Reading ports…"),
                "Notices shows independent tasks");
            secondary.Dispose();
            Check(working.Text?.Contains("Opening terminal…") == true && !working.Text.Contains("Reading ports…"),
                "Notices removes completed tasks");
            primary.Dispose();
            Check(!working.IsVisible, "No stale tasks in Notices");
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "status-history");
            var list = Named<ListBox>(window, "NoticeList");
            Check(list.ItemCount == 4 && list.GetVisualDescendants().OfType<Button>()
                .Any(button => button.Name == "NoticeHistoryAction"), "The history lists the notices and their actions.");
        }
        finally
        {
            Detach(window);
            other.Close();
            window.Close();
        }
        Console.WriteLine("PASS status bar: destination, pinned failure, own list per window, offline and background");
    }

    /// <summary>Makes the window show a session of a host that is never asked anything.</summary>
    internal static void Attach(TerminalWindow window, SessionInfo shown, params SessionInfo[] others)
    {
        // A connection that is never used: the window only asks whether there is one.
        ConnectedFixture.StopResizing(window);
        SetConnection(window, ConnectedFixture.Uncalled());
        var attachment = Field(window.Controller, "state");
        attachment.GetType().GetMethod("Reset", Members, [typeof(SessionInfo)])!.Invoke(attachment, [shown]);
        var frame = new TerminalFrame(0, 80, 24, 0, 0, true, false, false, [], []);
        attachment.GetType().GetMethod("Apply", Members)!.Invoke(attachment, [new View(shown, frame)]);
        SessionInfo[] sessions = [shown, .. others];
        typeof(SessionController).GetProperty("Sessions")!.SetValue(window.Controller, sessions);
        window.RefreshInventory(sessions, shown, connected: true);
    }

    /// <summary>Before the window closes, which must not speak to that connection.</summary>
    internal static void Detach(TerminalWindow window) => SetConnection(window, null);

    private static void SetConnection(TerminalWindow window, Connection? connection)
    {
        var host = Field(window.Controller, "host");
        host.GetType().GetProperty("Current", Members)!.SetValue(host, connection);
    }

    private static object Field(object owner, string name) =>
        owner.GetType().GetField(name, Members)!.GetValue(owner)!;

    private static void Refresh(TerminalWindow window)
    {
        typeof(TerminalWindow).GetMethod("Refresh", Members, Type.EmptyTypes)!.Invoke(window, null);
        VisualConsistencyChecks.Flush(window);
    }

    private static T Named<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    private static bool Visible(Window window, string name) => window.GetVisualDescendants().OfType<Control>()
        .Single(control => control.Name == name).IsEffectivelyVisible;

    private static void Click(Window window, string name)
    {
        Named<Button>(window, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        VisualConsistencyChecks.Flush(window);
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
