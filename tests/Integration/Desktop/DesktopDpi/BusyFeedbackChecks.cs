using System.Reflection;
using AL.Desktop;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

internal static class BusyFeedbackChecks
{
    internal static void Run(Action<Window, double> setScaling)
    {
        CheckWidthsAndTheme(setScaling);
        CheckSlowOperation();
        var window = new TerminalWindow(diagnostic: true) { Width = 900, Height = 680 };
        window.Show();
        try
        {
            Flush(window);
            CheckChrome(window);
        }
        finally { window.Close(); }
        Console.WriteLine("PASS busy feedback delay, replacement, item counts, label fit, stable size, theme, and automation");
    }

    private static void CheckSlowOperation()
    {
        var idle = new TextBlock { Text = "Choose a file" };
        var indicator = new BusyIndicator(Brushes.White, idle);
        var window = new Window { Width = 380, Height = 100, Content = indicator };
        window.Show();
        try
        {
            using (indicator.Begin("Quick read…")) Flush(window);
            Check(idle.Opacity == 1, "fast operations do not flash");
            var old = indicator.Begin("Loading…");
            using (var transfer = indicator.Begin("Copying files…", 12))
            {
                old.Dispose();
                Task.Run(() => transfer.Report(5)).GetAwaiter().GetResult();
                using var delay = new CancellationTokenSource(420);
                Dispatcher.UIThread.MainLoop(delay.Token);
                Flush(window);
                var labels = indicator.GetVisualDescendants().OfType<TextBlock>().ToArray();
                Check(idle.Opacity == 0 && labels.Any(t => t.Text == "Copying files…" && t.IsEffectivelyVisible &&
                    AutomationProperties.GetName(t) == t.Text) && labels.Any(t => t.Text?.Contains("5 / 12") == true),
                    "newer operation remains visible with progress from its worker");
                idle.Text = "One file was skipped";
            }
            Flush(window);
            Check(idle.Opacity == 1 && idle.Text == "One file was skipped", "completion preserves the result");
        }
        finally { window.Close(); }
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
                ("Earlier", "Searching…"),
                ("Open", "Opening session…"), ("Restore", "Restoring…"), ("Save", "Saving…")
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
        Check(AutomationProperties.GetName(newScreen) == "New screen" &&
            (ToolTip.GetTip(newScreen) as string)?.Contains("Ctrl+Shift+T") == true, "idle New screen is named and shows its shortcut");
        var refresh = typeof(TerminalWindow).GetMethod("RefreshScreenLaunchFeedback", privateInstance)!;
        var opening = typeof(TerminalWindow).GetField("openingScreen", privateInstance)!;
        opening.SetValue(window, true);
        refresh.Invoke(window, null);
        Check(AutomationProperties.GetName(newScreen) == "Opening screen…" && !newScreen.IsEnabled &&
            newScreen.GetVisualDescendants().OfType<TextBlock>().Single().IsVisible,
            "pending New screen is disabled, marked busy and describes its operation");
        opening.SetValue(window, false);
        refresh.Invoke(window, null);
        Check(AutomationProperties.GetName(newScreen) == "New screen" &&
            !newScreen.GetVisualDescendants().OfType<TextBlock>().Single().IsVisible,
            "the busy mark leaves after the launch");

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
        Check(observe.Title.StartsWith("Show read-only copy below · ", StringComparison.Ordinal) &&
            observe.Category == PaletteCategory.Pane && observe.Target.Contains("12000") &&
            observe.Matches("show read-only copy below 12000"), "the read-only copy is searchable by PID");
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
