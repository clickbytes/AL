using System.Reflection;
using AL.Desktop;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

internal static class BusyFeedbackChecks
{
    internal static void Run(Action<Window, double> setScaling)
    {
        CheckWidthsAndTheme(setScaling);
        var window = new TerminalWindow(diagnostic: true) { Width = 900, Height = 680 };
        window.Show();
        try
        {
            Flush(window);
            CheckChrome(window);
            CheckHostList(window);
        }
        finally { window.Close(); }
        Console.WriteLine("PASS busy feedback label fit, stable size, theme, automation, and Session Manager");
    }

    private static void CheckWidthsAndTheme(Action<Window, double> setScaling)
    {
        var window = new Window { Width = 440, Height = 200 };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        window.Content = buttons;
        var unaffected = new Button { Content = "Other action" };
        buttons.Children.Add(unaffected);
        window.Show();
        try
        {
            var labels = new (string Idle, string Pending)[]
            {
                ("Earlier", "Searching…"), ("Layouts", "Loading layouts…"),
                ("Open", "Opening session…"), ("Restore", "Restoring…"), ("Save", "Saving…"),
                ("Open host", "Opening host 2147483647…")
            };
            foreach (var scale in new[] { 1.0, 1.25, 1.5, 2.0 })
            {
                setScaling(window, scale);
                foreach (var (idle, pending) in labels)
                    CheckLabel(window, buttons, unaffected, idle, pending);
            }
        }
        finally { window.Close(); }
    }

    private static void CheckLabel(Window window, StackPanel buttons, Button unaffected, string idle, string pending)
    {
        var theme = TerminalTheme.All.First();
        var target = WorkspaceButtonStyle.CreateThemed(idle, WorkspaceButtonVariant.Secondary, theme);
        OperationButtonState.ReserveWidth(target, pending);
        var idleName = $"{idle} · Shortcut";
        AutomationProperties.SetName(target, idleName);
        buttons.Children.Insert(0, target);
        try
        {
            Flush(window);
            var originalSize = target.Bounds.Size;
            var otherBounds = unaffected.Bounds;
            using (OperationButtonState.Begin(target, pending))
            {
                Flush(window);
                if (target.Content is not TextBlock label)
                    throw new InvalidOperationException("Busy button is missing its pending label.");
                var required = new TextBlock { Text = pending, FontFamily = label.FontFamily, FontSize = label.FontSize };
                required.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Check(label.Bounds.Width >= required.DesiredSize.Width - 1,
                    $"clipped {pending} at {window.RenderScaling}: label={label.Bounds.Width}, required={required.DesiredSize.Width}, button={target.Bounds.Width}, reserved={target.MinWidth}");
                Check(AutomationProperties.GetName(target) == pending && unaffected.Bounds == otherBounds &&
                    unaffected.Content is "Other action", "only the targeted button exposes the pending label");
                foreach (var newTheme in TerminalTheme.All)
                {
                    var colors = new ThemeColors(newTheme);
                    WorkspaceButtonStyle.ApplyTheme(target, WorkspaceButtonVariant.Secondary, colors,
                        Color.Parse(newTheme.Border), colors.Danger);
                    Flush(window);
                    Check(target.Bounds.Size == originalSize && ReferenceEquals(target.Content, label) &&
                        AutomationProperties.GetName(target) == pending, "theme and pending label preserve button size and state");
                }
            }
            Flush(window);
            Check(Equals(target.Content, idle) && AutomationProperties.GetName(target) == idleName &&
                target.Bounds.Size == originalSize, "idle content and accessible name are restored");
        }
        finally { buttons.Children.Remove(target); }
    }

    private static void CheckChrome(TerminalWindow window)
    {
        const BindingFlags privateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        var newScreen = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "NewTerminalTab");
        Check(AutomationProperties.GetName(newScreen)?.Contains("Ctrl+Shift+T") == true, "idle New screen includes shortcut");
        var refresh = typeof(TerminalWindow).GetMethod("RefreshScreenLaunchFeedback", privateInstance)!;
        var opening = typeof(TerminalWindow).GetField("openingScreen", privateInstance)!;
        opening.SetValue(window, true);
        refresh.Invoke(window, null);
        Check(AutomationProperties.GetName(newScreen) == "Opening screen…", "pending New screen describes its operation");
        opening.SetValue(window, false);
        refresh.Invoke(window, null);
        Check(AutomationProperties.GetName(newScreen)?.Contains("Ctrl+Shift+T") == true,
            "launch feedback refresh preserves accessible shortcut");

        var terminal = new SessionInfo(Guid.NewGuid(), "pwsh", 12000, 1, 1, true, false);
        SessionInfo[] entries = [terminal];
        var sessions = window.Controller.GetType().GetProperty("Sessions",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
        sessions.SetValue(window.Controller, entries);
        window.RefreshInventory(entries, terminal, connected: true);
        Flush(window);
        var commands = typeof(TerminalWindow).GetMethod("Commands", privateInstance)!;
        var choices = (IEnumerable<WorkspaceCommand>)commands.Invoke(window, null)!;
        var observe = choices.Single(command => command.Id == "terminal.observeBelow");
        Check(observe.Title == "Observe terminal below" && observe.Category == PaletteCategory.Terminal &&
            observe.Target.Contains("12000") &&
            observe.Matches("observe terminal below 12000"), "Observe PID appears once and remains searchable");
    }

    private static void CheckHostList(TerminalWindow window)
    {
        var open = new TaskCompletionSource();
        var entries = Enumerable.Range(8100, 16).Select((pid, index) =>
            new HostEntry(pid, $"Host fixture {index}", [], index == 0, index + 1)).ToArray();
        var manager = window.ShowManagerAsync(() => Task.FromResult(entries), _ => open.Task);
        Flush(window);
        var host = AlDialogHost.For(window);
        var surface = host.Surface ?? throw new InvalidOperationException("Expected Session Manager overlay.");
        var row = surface.GetVisualDescendants().OfType<Button>().Single(button => AutomationProperties.GetName(button) == "Open host");
        var close = surface.GetVisualDescendants().OfType<Button>().Single(button => button.Content is "Close");
        var scroll = surface.GetVisualDescendants().OfType<ScrollViewer>().Single(view => view.Name == "SessionManagerHostScroll");
        var before = row.Bounds.Size;
        row.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Flush(window);
        Check(AutomationProperties.GetName(row) == "Opening host 8100…" && !row.IsEnabled &&
            row.Bounds.Size == before && close.IsEffectivelyEnabled && scroll.IsEffectivelyEnabled, "launch state stays in the clicked row");
        scroll.Offset = new Vector(0, 100);
        Flush(window);
        Check(scroll.Offset.Y > 0, "host list scrolls during launch");
        close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Flush(window);
        Check(host.Surface is null && manager.IsCompletedSuccessfully, "Close remains available during launch");
        open.SetResult();
        Flush(window);
        Check(host.Surface is null, "late launch result does not restore the manager");
    }

    private static void Flush(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    private static void Check(bool result, string description)
    {
        if (!result) throw new InvalidOperationException(description);
    }
}
