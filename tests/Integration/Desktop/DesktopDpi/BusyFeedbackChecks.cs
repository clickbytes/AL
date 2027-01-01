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
        CheckIndependentOperations();
        var window = new TerminalWindow(diagnostic: true) { Width = 900, Height = 680 };
        window.Show();
        try
        {
            Flush(window);
            CheckChrome(window);
            CheckDelayedPreview(window);
        }
        finally { window.Close(); }
        Console.WriteLine("PASS busy feedback delay, replacement, item counts, label fit, stable size, theme, and automation");
    }

    private static void CheckIndependentOperations()
    {
        var indicator = new BusyIndicator(Brushes.White, concurrent: true);
        var panel = new Border { Child = indicator };
        var window = new Window { Width = 480, Height = 100, Content = panel };
        bool Has(string value) => indicator.GetVisualDescendants().OfType<TextBlock>()
            .Any(t => t.IsEffectivelyVisible && t.Text?.Contains(value, StringComparison.Ordinal) == true);
        window.Show();
        try
        {
            using var fallback = indicator.BeginFallback("Palette");
            using var first = indicator.Begin("Loading project…");
            Check(indicator.BeginFallback("Another palette action") is null, "specific feedback owns the action");
            using var copy = indicator.Begin("Copying…", 9);
            copy.ShowItem("input.txt");
            copy.Report(3);
            DispatcherPump.Until(() => Has("3 / 9"), "concurrent operation counts");
            Check(Has("3 / 9"), "concurrent operation counts");
            Check(Has("+1") && Has("input.txt") && !Has("Palette") &&
                AutomationProperties.GetHelpText(indicator)?.Contains("Loading project…") == true,
                "foreground item and accessible summary");
            copy.Dispose();
            Check(Has("Loading project…") && !Has("+1"), "finishing newer work restores the other request");
            panel.IsVisible = false;
            Flush(window);
            Check(indicator.GetVisualDescendants().OfType<TextBlock>().All(t => string.IsNullOrEmpty(t.Text)),
                "hiding ancestor stops the feedback clock");
            panel.IsVisible = true;
            DispatcherPump.Until(() => Has("Loading project…"), "resume after hidden group");
            Check(Has("Loading project…"), "resume after hidden group");
            first.Dispose();
            Check(!Has("Loading") && !Has("Palette"), "no stale fallback after the work ends");
        }
        finally { window.Close(); }
    }

    private static void CheckDelayedPreview(TerminalWindow window)
    {
        var read = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var host = AlDialogHost.For(window);
        var pending = PreviewRead.RunAsync(window.Dialogs, "Sample", "Reading…", read.Task, () => true);
        Check(!host.IsOpen, "preview skips the placeholder for a fast read");
        SubstituteSessionHost.WaitUntil(() => host.IsOpen, "slow preview offers dismissal");
        host.Cancel();
        SubstituteSessionHost.WaitUntil(() => pending.IsCompleted, "cancel preview without waiting for disk");
        read.SetResult("Late preview");
        Flush(window);
        Check(pending.GetAwaiter().GetResult() is null && !host.IsOpen, "late preview discarded");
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
                DispatcherPump.Until(() => idle.Opacity == 0 && indicator.GetVisualDescendants().OfType<TextBlock>()
                    .Any(t => t.Text?.Contains("5 / 12") == true), "the progress of the newer operation did not show");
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
        var opening = window.Phases.Enter(WindowPhase.OpeningScreen,
            refusal => throw new InvalidOperationException(refusal))!;
        refresh.Invoke(window, null);
        Check(AutomationProperties.GetName(newScreen) == "Opening screen…" && !newScreen.IsEnabled &&
            newScreen.GetVisualDescendants().OfType<TextBlock>().Single().IsVisible,
            "pending New screen is disabled, marked busy and describes its operation");
        opening.Dispose();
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
