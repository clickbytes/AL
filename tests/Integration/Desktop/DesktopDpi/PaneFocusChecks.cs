using System.Reflection;
using AL.Desktop;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;

internal static class PaneFocusChecks
{
    const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static void Run(Action<Window, double> setScaling)
    {
        var first = new SessionInfo(Guid.NewGuid(), "pwsh", 12001, 1, 1, true, false);
        var second = new SessionInfo(Guid.NewGuid(), "pwsh", 12002, 1, 1, true, false);
        var window = new TerminalWindow(diagnostic: true) { Width = 900, Height = 580 };
        try
        {
            window.Show();
            var state = (WindowPaneState)typeof(TerminalWindow).GetField("paneState", Members)!.GetValue(window)!;
            SetCurrent(window.Controller, first);
            window.RefreshInventory([first], first, connected: true);
            var screen = state.DisplayedScreen ?? throw new InvalidOperationException("No screen for primary pane.");
            var primary = new WorkspacePane(screen, first.Id);
            var other = new WorkspacePane(Guid.NewGuid(), second.Id);
            if (!WorkspaceLayout.TryRestore(new WorkspaceSplit(Guid.NewGuid(), WorkspaceAxis.Horizontal, 50, primary, other),
                    primary.PaneId, out var layout))
                throw new InvalidOperationException("Invalid split fixture.");
            var activate = typeof(TerminalWindow).GetMethod("ActivateWorkspacePane", Members)!.CreateDelegate<Action<Guid>>(window);
            var split = new WorkspacePaneView(other, activate, TerminalTheme.Carbon);
            state.Views.Add(other.PaneId, split);
            SetCurrent(split.Controller, second);
            typeof(TerminalWindow).GetMethod("ShowPaneLayout", Members)!.Invoke(window, [layout]);
            VisualConsistencyChecks.Flush(window);
            var outline = window.GetVisualDescendants().OfType<Border>().Single(border => border.Name == "PrimaryPaneOutline");
            if (split.Header.DisplayName != "PowerShell 7 · 2")
                throw new InvalidOperationException("The split header must distinguish duplicate shell names.");
            typeof(TerminalWindow).GetMethod("FocusPane", Members)!.Invoke(window, [other.PaneId]);
            typeof(TerminalWindow).GetMethod("ShowInputDestination", Members)!.Invoke(window, ["Terminal"]);
            var destination = window.GetVisualDescendants().OfType<TextBlock>().Single(label => label.Name == "WorkspaceInputTarget");
            if (destination.Text != $"Keys go to {split.Header.DisplayName} · {second.ProcessId}")
                throw new InvalidOperationException("The input destination does not use the same pane name as the header.");
            split.Controller.Changed += typeof(TerminalWindow).GetMethod("RefreshActivePane", Members)!
                .CreateDelegate<Action>(window);
            window.ReportUiFailure();
            var status = (TextBlock)typeof(TerminalWindow).GetField("status", Members)!.GetValue(window)!;
            if (status.Text != UiFailureReporter.Status)
                throw new InvalidOperationException("An action failure was not displayed with the split pane active.");
            foreach (var theme in TerminalTheme.All)
            {
                VisualConsistencyChecks.SetTheme(window, theme);
                foreach (var scale in new[] { 1.0, 2.0 })
                {
                    setScaling(window, scale);
                    typeof(TerminalWindow).GetMethod("FocusPane", Members)!.Invoke(window, [primary.PaneId]);
                    Check(window.Terminal, outline, split, theme);
                    VisualConsistencyChecks.Capture(window, theme, scale, "focus-primary");
                    Press(Key.Right, PhysicalKey.ArrowRight);
                    Check(split.Terminal, split, outline, theme);
                    VisualConsistencyChecks.Capture(window, theme, scale, "focus-split");
                    Press(Key.Left, PhysicalKey.ArrowLeft);
                    Check(window.Terminal, outline, split, theme);
                }
            }
            var bindings = (Dictionary<Guid, WorkspacePaneSnapshot>)typeof(TerminalWindow)
                .GetField("restoredPaneBindings", Members)!.GetValue(window)!;
            bindings.Add(other.PaneId, new WorkspacePaneSnapshot(other.PaneId, "pwsh"));
            SetCurrent(split.Controller, null);
            split.SetPlaceholder("PowerShell 7", WorkspaceRestoreStatus.Interrupted);
            typeof(TerminalWindow).GetMethod("ShowPaneLayout", Members)!.Invoke(window, [layout]);
            VisualConsistencyChecks.Flush(window);
            if (!split.Header.GetVisualDescendants().OfType<TextBlock>()
                    .Any(label => label.Text?.Contains("Interrupted", StringComparison.Ordinal) == true))
                throw new InvalidOperationException("The saved profile obscured the interrupted terminal status.");

            void Press(Key key, PhysicalKey physical)
            {
                const RawInputModifiers modifiers = RawInputModifiers.Control | RawInputModifiers.Alt;
                window.KeyPress(key, modifiers, physical, "");
                window.KeyRelease(key, modifiers, physical, "");
                VisualConsistencyChecks.Flush(window);
            }
        }
        finally { window.Close(); }
        Console.WriteLine("PASS primary and split pane keyboard focus at 100% and 200% in eight themes");
    }

    private static void SetCurrent(SessionController controller, SessionInfo? session)
    {
        var attachment = typeof(SessionController).GetField("state", Members)!.GetValue(controller)!;
        attachment.GetType().GetProperty("Current", Members)!.SetValue(attachment, session);
    }

    private static void Check(TerminalView terminal, Border active, Border inactive, TerminalTheme theme)
    {
        var colors = new ThemeColors(theme);
        if (!terminal.IsFocused || !terminal.IsEffectivelyVisible || active.BorderThickness != new Avalonia.Thickness(1) ||
            active.BorderBrush is not ISolidColorBrush brush || brush.Color != colors.Focus ||
            inactive.BorderBrush is not ISolidColorBrush otherBrush || otherBrush.Color == colors.Focus ||
            ThemeColors.Contrast(brush.Color, Color.Parse(theme.Background)) < 3 || ThemeColors.Contrast(brush.Color, colors.Surface) < 3)
            throw new InvalidOperationException($"Unexpected pane focus or outline in {theme.Name}.");
    }
}
